using System.IO;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;
using SpeedEmulator.Models;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TesseractOCR;
using TesseractOCR.Enums;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Geometry;

namespace SpeedEmulator.Services;

public interface IPdfImportService
{
    bool IsBankSupported(Bank bank);

    string GetUnsupportedBankMessage(Bank bank);

    string? PickImportFile();

    Task<PdfImportResult> ImportBankUsersAsync(string path, Bank bank, CancellationToken cancellationToken = default);

    Task<PdfImportResult> ImportFlowRecordsAsync(string path, Bank bank, BankUser bankUser, CancellationToken cancellationToken = default);

    Task<PdfImportResult> ImportBankUserAndFlowRecordsAsync(string path, Bank bank, BankUser bankUser, CancellationToken cancellationToken = default);
}

public sealed partial class PdfImportService : IPdfImportService
{
    private const int MaxRawTextPreviewLength = 6000;
    private static readonly char[] PdfWhitespaceCharacters = [' ', '\t', '\r', '\n', '\u00a0'];
    private static readonly BankPdfTemplateDefinition[] SupportedTemplates =
    [
        new("中行", "中国银行个人交易流水 PDF", ["中国银行交易流水明细清单", "借记卡号", "客户姓名", "记账日期"]),
        new("工行", "中国工商银行个人借记账户历史明细 PDF", ["中国工商银行借记账户历史明细", "卡号", "户名", "收入/支出金额"]),
        new("建行", "中国建设银行个人活期账户交易明细 PDF", ["中国建设银行个人活期账户全部交易明细", "卡号/账号", "客户名称", "交易金额"]),
        new("民生", "中国民生银行个人账户对账单 PDF", ["个人账户对账单", "中国民生银行", "客户姓名", "客户账号"]),
        new("农行", "中国农业银行个人账户活期交易明细 PDF", ["中国农业银行账户活期交易明细清单", "户名", "账户", "电子流水号"]),
        new("招行", "招商银行个人交易流水 PDF", ["招商银行交易流水", "Transaction Statement of China Merchants Bank", "记账日期", "对手信息"]),
        new("平安", "平安银行个人账户交易明细清单 PDF", ["平安银行个人账户交易明细清单", "Transaction Details List of Personal Account", "交易对手信息"]),
        new("浦发", "上海浦东发展银行个人客户交易流水专用回单 PDF", ["上海浦东发展银行个人客户交易流水专用回单", "Transaction Statement of Shanghai Pudong Development Bank", "对手账号"]),
        new("兴业", "兴业银行个人交易流水 PDF", ["兴业银行", "记账日期", "摘要", "支/收", "交易金额"]),
        new("邮政", "中国邮政储蓄银行借记账户历史明细 PDF", ["中国邮政储蓄银行借记账户历史明细", "卡号/账号", "外部系统流水"]),
        new("中信", "中信银行个人账户交易明细 PDF", ["账户交易明细", "Transaction details", "交易日期", "账户余额"]),
        new("光大", "中国光大银行账户明细查询清单 PDF", ["中国光大银行账户明细查询清单", "Transaction Statement of China Everbright Bank", "客户账号", "交易日期"]),
        new("广发", "广发银行个人账户交易流水证明 PDF", ["个人账户交易流水证明", "广发银行股份有限公司", "交易时间", "交易金额"]),
        new("华夏", "华夏银行个人账户交易明细 PDF", ["记账日期", "Accounting Date", "对方卡/账号", "华夏银行股份有"]),
        new("微信", "微信支付交易明细证明 PDF", ["微信支付交易明细证明", "微信号", "交易明细对应时间段", "交易单号"]),
        new("支付宝", "支付宝交易流水证明 PDF", ["支付宝支付科技有限公司", "交易流水证明", "支付宝账号", "交易时间段"]),
        new("浦发对公", "上海浦东发展银行对公电子对账单 PDF", ["上海浦东发展银行电子对账单", "客户名称", "Account Number", "交易流水号"]),
        new("兴业对公", "兴业银行对公交易明细对账单 PDF", ["兴业银行", "交易明细对账单", "活期账号", "对方账号"]),
        new("招行对公", "招商银行对公账务明细清单 PDF", ["账务明细清单", "Statement Of Account", "开户银行", "账户名称"]),
        new("中行对公", "中国银行对公账户对账单 PDF", ["Account No.", "Account Name", "开户行", "借方发生额"]),
        new("中信对公", "中信银行对公账户交易明细 PDF", ["账户交易明细", "查询周期", "账户：", "柜员交易号"]),
        new("工行对公", "中国工商银行对公账户明细清单 PDF", ["中国工商银行账户明细清单", "本方账号户名", "对方账号", "借贷标志"]),
        new("光大对公", "中国光大银行对公账户对账单 PDF", ["中国光大银行对公账户对账单", "账户名称", "借/贷", "流水号"]),
        new("建行对公", "中国建设银行对公活期存款明细账/账户明细信息 PDF", ["中国建设银行"]),
        new("邮政对公", "中国邮政储蓄银行账户交易明细专用回单 PDF", ["中国邮政储蓄银行账户交易明细专用回单", "收入总金额", "支出总金额", "交易流水号", "全局路由号"]),
        new("交行对公", "交通银行对公明细对账单 PDF", ["交通银行", "明细对账单", "会计日期", "对方账号"]),
        new("民生对公", "中国民生银行对公单位账户对账单 PDF", ["单位账户对账单", "客户名称", "客户账号", "对方户名/账号"]),
        new("农行对公", "中国农业银行对公账户明细 PDF", ["账户明细", "户名", "收入金额", "对方开户行"])
    ];

    private static readonly string[] PsbcCorporateColumnHeaders =
    [
        "序号", "交易时间", "记账日期", "支出金额", "收入金额", "余额", "对方账号",
        "对方户名", "对方行名", "用途", "附言", "摘要", "交易流水号", "全局路由号"
    ];

    private static readonly Lazy<IReadOnlyDictionary<char, IReadOnlyList<PsbcBinaryGlyph>>> PsbcStampCodeTemplates =
        new(CreatePsbcStampCodeTemplates, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly string[] IcbcPersonalChannels =
    [
        "电话银行",
        "网上银行",
        "快捷支付",
        "手机银行",
        "批量业务",
        "ATM交易",
        "其他",
        "柜面",
        "ATM",
        "POS交易",
        "POS",
        "\u4e2d\u95f4\u4e1a\u52a1\u540e\u53f0\u65b9\u5f0f",
        "\u4fe1\u8d37\u53f0\u5e10\u63a5\u53e3",
        "\u81ea\u52a9\u7ec8\u7aef"
    ];

    private static readonly HuaxiaColumnSpec[] HuaxiaPersonalElectronicColumns =
    [
        new("Date", 30, 76),
        new("Summary", 76, 124),
        new("Amount", 124, 176),
        new("Balance", 176, 218),
        new("TradeUnit", 218, 264),
        new("OppositeName", 264, 342),
        new("OppositeAccount", 342, 416),
        new("OppositeBank", 416, 496),
        new("Remark", 496, 570)
    ];

    private static readonly PdfPositionedColumnSpec[] PingAnPersonalColumns =
    [
        new("Sequence", 44, 78),
        new("Date", 78, 135),
        new("Amount", 135, 190),
        new("Balance", 190, 260),
        new("TradePlace", 260, 340),
        new("Summary", 340, 405),
        new("Remark", 405, 465),
        new("Counterparty", 465, 600)
    ];

    private static readonly PdfPositionedColumnSpec[] AbcPersonalColumns =
    [
        new("Date", 45, 86),
        new("Time", 86, 127),
        new("Summary", 127, 168),
        new("Amount", 168, 208),
        new("Balance", 208, 249),
        new("OppositeInfo", 249, 307),
        new("LogNumber", 307, 347),
        new("Channel", 347, 389),
        new("Remark", 389, 570)
    ];

    // The personal CMB statement is a fixed six-column layout. Counterparty text can
    // start above the date baseline and wrap onto the following line, so it must be
    // parsed independently from the corporate CMB statement and from text-order rows.
    private static readonly PdfPositionedColumnSpec[] CmbPersonalColumns =
    [
        new("Date", 30, 95),
        new("Currency", 95, 145),
        new("Amount", 145, 225),
        new("Balance", 225, 300),
        new("Summary", 300, 410),
        new("Counterparty", 410, 575)
    ];

    // The personal Bank of Communications statement uses a fixed A4 six-column
    // table. This is deliberately separate from the existing corporate BOCOM
    // layout, whose page size and column order are entirely different.
    private static readonly PdfPositionedColumnSpec[] BocomPersonalColumns =
    [
        new("Date", 40, 106),
        new("TradePlace", 106, 249),
        new("TradeType", 249, 328),
        new("Direction", 328, 376),
        new("Amount", 376, 479),
        new("Balance", 479, 600)
    ];

    private static readonly PdfPositionedColumnSpec[] SpdbPersonalColumns =
    [
        new("Date", 88, 130),
        new("Time", 130, 173),
        new("Account", 173, 228),
        new("TransactionName", 228, 282),
        new("Amount", 282, 337),
        new("Balance", 337, 379),
        new("OppositeName", 379, 421),
        new("OppositeAccount", 421, 466),
        new("Summary", 466, 512)
    ];

    private static readonly PdfPositionedColumnSpec[] CiticPersonalColumns =
    [
        new("Date", 0, 75),
        new("Credit", 75, 143),
        new("Debit", 143, 211),
        new("Balance", 211, 281),
        new("Summary", 281, 370),
        new("OppositeAccount", 370, 482),
        new("OppositeName", 482, 595)
    ];

    private static readonly PdfPositionedColumnSpec[] BocPersonalElectronicColumns =
    [
        new("Date", 36, 100),
        new("Time", 100, 165),
        new("Currency", 165, 230),
        new("Amount", 230, 300),
        new("Balance", 300, 343),
        new("ProductName", 343, 398),
        new("Channel", 398, 445),
        new("TradePlace", 445, 516),
        new("Remark", 516, 593),
        new("OppositeName", 593, 671),
        new("OppositeAccount", 671, 744),
        new("OppositeBank", 744, 813)
    ];

    // WeChat statements keep the eight transaction fields in stable vertical columns.
    // Content-order extraction loses those boundaries whenever a counterparty or an order
    // number wraps, so use the table geometry before falling back to text-order parsing.
    private const double DefaultWechatMerchantOrderBoundary = 468d;

    private static PdfPositionedColumnSpec[] CreateWechatPersonalColumns(double merchantOrderBoundary) =>
    [
        new("TradeOrder", 35, 148),
        new("TradeTime", 148, 208),
        new("TradeType", 208, 256),
        new("Direction", 256, 318),
        new("PaymentMethod", 318, 370),
        new("Amount", 370, 418),
        new("Counterparty", 418, merchantOrderBoundary),
        new("MerchantOrder", merchantOrderBoundary, 560)
    ];

    private static readonly PdfPositionedColumnSpec[] SpdbCorporateColumns =
    [
        new("Date", 18, 82),
        new("Serial", 82, 165),
        new("Debit", 165, 266),
        new("Credit", 266, 356),
        new("Balance", 356, 442),
        new("OppositeBank", 442, 555),
        new("OppositeName", 555, 640),
        new("Summary", 640, 730),
        new("Remark", 730, 830)
    ];

    private static readonly PdfPositionedColumnSpec[] CiticCorporateColumns =
    [
        new("Date", 20, 82),
        new("TellerSerial", 82, 155),
        new("Summary", 155, 255),
        new("OppositeAccount", 255, 350),
        new("OppositeName", 350, 510),
        new("FundBook", 510, 610),
        new("Debit", 610, 690),
        new("Credit", 690, 760),
        new("Balance", 760, 835)
    ];

    private static readonly PdfPositionedColumnSpec[] IcbcCorporateColumns =
    [
        new("OppositeAccount", 35, 112),
        new("Date", 112, 143),
        new("Time", 143, 172),
        new("Direction", 172, 225),
        new("OppositeName", 225, 305),
        new("OppositeBankNo", 305, 365),
        new("Usage", 365, 430),
        new("Summary", 430, 496),
        new("Remark", 496, 555),
        new("Balance", 555, 620),
        new("Amount", 620, 675),
        new("PostingDate", 675, 744),
        new("AvailableBalance", 744, 810)
    ];

    private static readonly PdfPositionedColumnSpec[] IcbcCorporateDebitCreditColumns =
    [
        new("Date", 35, 74),
        new("Time", 74, 112),
        new("OwnAccount", 112, 180),
        new("OppositeName", 180, 280),
        new("OppositeAccount", 280, 360),
        new("OppositeBank", 360, 440),
        new("VoucherNum", 440, 485),
        new("Direction", 485, 515),
        new("Debit", 515, 575),
        new("Credit", 575, 625),
        new("Summary", 625, 690),
        new("Usage", 690, 750),
        new("Balance", 750, 820)
    ];

    private static readonly PdfPositionedColumnSpec[] BocomCorporateColumns =
    [
        new("Index", 18, 42),
        new("AccountingDate", 42, 82),
        new("TradeDate", 82, 122),
        new("TradeName", 122, 166),
        new("VoucherType", 166, 212),
        new("VoucherNum", 212, 260),
        new("Debit", 260, 324),
        new("Credit", 324, 382),
        new("Balance", 382, 466),
        new("CardNo", 466, 516),
        new("TradePlace", 516, 564),
        new("OppositeAccount", 564, 610),
        new("OppositeName", 610, 658),
        new("OppositeBank", 658, 706),
        new("Summary", 706, 756),
        new("Serial", 756, 832)
    ];

    private static readonly PdfPositionedColumnSpec[] CmbcCorporateColumns =
    [
        new("DateTime", 18, 58),
        new("Summary", 58, 198),
        new("VoucherType", 198, 232),
        new("VoucherNum", 232, 270),
        new("Debit", 300, 352),
        new("Credit", 378, 426),
        new("Balance", 456, 498),
        new("Serial", 498, 542),
        new("Counterparty", 542, 705),
        new("OppositeBank", 705, 832)
    ];

    private static readonly PdfPositionedColumnSpec[] AbcCorporateColumns =
    [
        new("DateTime", 20, 82),
        new("Income", 92, 152),
        new("Expense", 162, 222),
        new("Balance", 232, 292),
        new("OppositeAccount", 292, 370),
        new("OppositeName", 370, 438),
        new("OppositeBank", 438, 516),
        new("Summary", 516, 580)
    ];

    public bool IsBankSupported(Bank bank)
    {
        return FindTemplate(bank) is not null;
    }

    public string GetUnsupportedBankMessage(Bank bank)
    {
        return CreateUnsupportedBankMessage(bank);
    }

    public string? PickImportFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入PDF",
            Filter = "PDF 文件 (*.pdf)|*.pdf|所有文件 (*.*)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public Task<PdfImportResult> ImportBankUsersAsync(string path, Bank bank, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var template = GetTemplateOrThrow(bank);
            cancellationToken.ThrowIfCancellationRequested();
            var document = ExtractDocumentCore(path, RequiresPositionedWordParsing(bank.Name), RequiresTableCellParsing(bank.Name));
            cancellationToken.ThrowIfCancellationRequested();
            ValidateTemplateOrThrow(bank, template, document);
            return ParseSpecializedBankPdf(path, bank, BankUser.CreateDraft(bank), document, PdfImportTarget.BankUsers);
        }, cancellationToken);
    }

    public Task<PdfImportResult> ImportFlowRecordsAsync(
        string path,
        Bank bank,
        BankUser bankUser,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var template = GetTemplateOrThrow(bank);
            cancellationToken.ThrowIfCancellationRequested();
            var document = ExtractDocumentCore(path, RequiresPositionedWordParsing(bank.Name), RequiresTableCellParsing(bank.Name));
            cancellationToken.ThrowIfCancellationRequested();
            ValidateTemplateOrThrow(bank, template, document);
            return ParseSpecializedBankPdf(path, bank, bankUser.Clone(), document, PdfImportTarget.FlowRecords);
        }, cancellationToken);
    }

    public Task<PdfImportResult> ImportBankUserAndFlowRecordsAsync(
        string path,
        Bank bank,
        BankUser bankUser,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var template = GetTemplateOrThrow(bank);
            cancellationToken.ThrowIfCancellationRequested();
            var document = ExtractDocumentCore(path, RequiresPositionedWordParsing(bank.Name), RequiresTableCellParsing(bank.Name));
            cancellationToken.ThrowIfCancellationRequested();
            ValidateTemplateOrThrow(bank, template, document);
            return ParseSpecializedBankPdf(path, bank, bankUser.Clone(), document, PdfImportTarget.BankUserAndFlowRecords);
        }, cancellationToken);
    }

    private static BankPdfTemplateDefinition GetTemplateOrThrow(Bank bank)
    {
        return FindTemplate(bank)
            ?? throw new InvalidDataException(CreateUnsupportedBankMessage(bank));
    }

    private static string CreateUnsupportedBankMessage(Bank bank)
    {
        var bankName = string.IsNullOrWhiteSpace(bank.Name)
            ? "当前银行"
            : $"{bank.Name}（{bank.GetBankType()}）";
        return $"{bankName}的 PDF 导入功能正在开发中，请先使用已实现的银行模板。";
    }

    private static BankPdfTemplateDefinition? FindTemplate(Bank bank)
    {
        if (!string.Equals(bank.Type, BankTypes.Personal, StringComparison.Ordinal)
            && !string.Equals(bank.Type, BankTypes.Corporate, StringComparison.Ordinal))
        {
            return null;
        }

        return SupportedTemplates.FirstOrDefault(item =>
            string.Equals(item.BankName, bank.Name?.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static void ValidateTemplateOrThrow(
        Bank bank,
        BankPdfTemplateDefinition template,
        PdfExtractedDocument document)
    {
        var signatureText = BuildTemplateSignatureText(document);
        if (string.Equals(bank.Name, "建行对公", StringComparison.OrdinalIgnoreCase))
        {
            if (GetCcbCorporateLayout(signatureText) != CcbCorporateLayout.Unsupported)
            {
                return;
            }

            throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
        }

        if (string.Equals(bank.Name, "邮政对公", StringComparison.OrdinalIgnoreCase))
        {
            if (IsSupportedPsbcCorporateLayout(document))
            {
                return;
            }

            throw new InvalidDataException(CreateUnsupportedPsbcCorporateLayoutMessage());
        }

        if (string.Equals(bank.Name, "工行对公", StringComparison.OrdinalIgnoreCase))
        {
            if (GetIcbcCorporateLayout(signatureText) != IcbcCorporateLayout.Unsupported)
            {
                return;
            }

            throw new InvalidDataException($"当前选择的 PDF 不是{bank.Name}{bank.GetBankType()} PDF 模板，请选择正确的 {template.DisplayName} 后再导入。");
        }

        if (string.Equals(bank.Name, "兴业对公", StringComparison.OrdinalIgnoreCase))
        {
            if (IsSupportedCibCorporateLayout(document))
            {
                return;
            }

            throw new InvalidDataException($"当前选择的 PDF 不是{bank.Name}{bank.GetBankType()} PDF 模板，请选择正确的 {template.DisplayName} 后再导入。");
        }

        if (string.Equals(bank.Name, "兴业", StringComparison.OrdinalIgnoreCase))
        {
            if (GetCibPersonalLayout(document) != CibPersonalLayout.Unsupported)
            {
                return;
            }

            throw new InvalidDataException(CreateUnsupportedCibPersonalLayoutMessage());
        }

        if (template.RequiredKeywords.All(item => signatureText.Contains(NormalizeTemplateSignatureText(item), StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        throw new InvalidDataException($"当前选择的 PDF 不是{bank.Name}{bank.GetBankType()} PDF 模板，请选择正确的 {template.DisplayName} 后再导入。");
    }

    private static string BuildTemplateSignatureText(PdfExtractedDocument document)
    {
        return NormalizeTemplateSignatureText(string.Join("\n", document.Lines
            .Take(160)
            .Select(item => item.Text)));
    }

    private static string NormalizeTemplateSignatureText(string value)
    {
        return string.Concat((value ?? string.Empty).Where(character => !char.IsWhiteSpace(character)));
    }

    private static bool RequiresPositionedWordParsing(string bankName)
    {
        return bankName switch
        {
            "中行" => true,
            "微信" => true,
            "平安" => true,
            "农行" => true,
            "交行" => true,
            "招行" => true,
            "浦发" => true,
            "中信" => true,
            "华夏" => true,
            "广发" => true,
            "支付宝" => true,
            "邮政" => true,
            "邮政对公" => true,
            "浦发对公" => true,
            "中信对公" => true,
            "工行对公" => true,
            "建行对公" => true,
            "交行对公" => true,
            "民生对公" => true,
            "农行对公" => true,
            "招行对公" => true,
            _ => false
        };
    }

    private static bool RequiresTableCellParsing(string bankName)
    {
        return string.Equals(bankName, "建行对公", StringComparison.Ordinal)
            || string.Equals(bankName, "邮政对公", StringComparison.Ordinal);
    }

    private static bool IsSupportedPsbcCorporateLayout(PdfExtractedDocument document)
    {
        var signatureText = BuildTemplateSignatureText(document);
        var required = new[]
        {
            "中国邮政储蓄银行账户交易明细专用回单",
            "账号",
            "户名",
            "收入总金额",
            "支出总金额",
            "收入总笔数",
            "支出总笔数",
            "起止日期",
            "数据查询导出时间"
        };
        return required.All(item => signatureText.Contains(item, StringComparison.Ordinal))
            && HasPsbcCorporateTableHeader(document);
    }

    private static string CreateUnsupportedPsbcCorporateLayoutMessage()
    {
        return "当前邮政对公 PDF 格式不支持。目前仅支持“中国邮政储蓄银行账户交易明细专用回单”横向14列表格格式。";
    }

    private static bool IsSupportedCibCorporateLayout(PdfExtractedDocument document)
    {
        return document.Lines.Any(line => Regex.IsMatch(
            CleanPdfValue(line.Text),
            @"^交易时间\s+摘要\s+凭证代号\s+支出\s+收入\s+收支方向\s+账户余额\s+对方账号\s+对方户名$"));
    }

    private static CcbCorporateLayout GetCcbCorporateLayout(string signatureText)
    {
        if (new[]
            {
                "中国建设银行股份有限公司活期存款明细账",
                "币别",
                "账户名称",
                "凭证种类",
                "凭证号码",
                "交易流水号"
            }.All(item => signatureText.Contains(item, StringComparison.OrdinalIgnoreCase)))
        {
            return CcbCorporateLayout.PaperLedger;
        }

        if (new[]
            {
                "中国建设银行账户明细信息",
                "本方户名",
                "查询时间段",
                "账户明细编号",
                "交易流水号",
                "企业流水号",
                "交易介质编号"
            }.All(item => signatureText.Contains(item, StringComparison.OrdinalIgnoreCase)))
        {
            return CcbCorporateLayout.AccountDetail;
        }

        return CcbCorporateLayout.Unsupported;
    }

    private static string CreateUnsupportedCcbCorporateLayoutMessage()
    {
        return "当前建行对公 PDF 格式不支持。目前仅支持“中国建设银行股份有限公司活期存款明细账”和“中国建设银行账户明细信息”两种格式。";
    }

    private static IcbcCorporateLayout GetIcbcCorporateLayout(string signatureText)
    {
        var common = new[] { "中国工商银行账户明细清单", "账号", "币种", "本方账号户名", "本方账号开户行", "时间范围" };
        if (!common.All(item => signatureText.Contains(item, StringComparison.Ordinal)))
        {
            return IcbcCorporateLayout.Unsupported;
        }

        if (new[] { "交易时间", "本方账号", "对方户名", "对方账号", "对方账户开户行", "凭证号", "借/贷", "借方发生额", "贷方发生额", "摘要", "用途", "余额" }
            .All(item => signatureText.Contains(item, StringComparison.Ordinal)))
        {
            return IcbcCorporateLayout.DebitCredit;
        }

        return IcbcCorporateLayout.Unsupported;
    }

    private static CibPersonalLayout GetCibPersonalLayout(PdfExtractedDocument document)
    {
        var signatureText = NormalizeTemplateSignatureText(string.Join('\n', document.Lines
            .Where(line => line.PageNumber == 1)
            .Select(line => line.Text)));
        var commonHeaders = new[]
        {
            "交易时间", "记账日期", "摘要", "支/收", "交易金额", "账户余额", "对方户名", "对方账户/对方银行"
        };
        if (!commonHeaders.All(item => signatureText.Contains(item, StringComparison.Ordinal)))
        {
            return CibPersonalLayout.Unsupported;
        }

        if (signatureText.Contains("兴业银行交易明细", StringComparison.Ordinal)
            && signatureText.Contains("交易地点", StringComparison.Ordinal)
            && signatureText.Contains("账户账号", StringComparison.Ordinal)
            && HasCibPersonalDetailsRecordShape(document.Lines))
        {
            return CibPersonalLayout.TransactionDetails;
        }

        if (signatureText.Contains("兴业银行交易流水", StringComparison.Ordinal)
            && !signatureText.Contains("交易地点", StringComparison.Ordinal)
            && signatureText.Contains("交易用途", StringComparison.Ordinal)
            && signatureText.Contains("账号", StringComparison.Ordinal)
            && document.Lines.Any(line => IsCibRecordStart(CleanPdfValue(line.Text))))
        {
            return CibPersonalLayout.LegacyTransactionFlow;
        }

        return CibPersonalLayout.Unsupported;
    }

    private static bool HasCibPersonalDetailsRecordShape(IReadOnlyList<PdfTextLine> lines)
    {
        foreach (var pageLines in lines.GroupBy(line => line.PageNumber))
        {
            var values = pageLines.Select(line => CleanPdfValue(line.Text)).ToList();
            for (var index = 0; index < values.Count; index++)
            {
                if (!IsCibDetailsRecordStart(values[index]))
                {
                    continue;
                }

                var sample = string.Join(' ', values.Skip(index).Take(8));
                if (Regex.IsMatch(
                    sample,
                    @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}\s+\d{8}\s+.+?\s+[支收]\s+[+-]?\d[\d,]*\.\d{2}\s+[+-]?\d[\d,]*\.\d{2}"))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string CreateUnsupportedCibPersonalLayoutMessage()
    {
        return "当前兴业个人 PDF 格式不支持。目前仅支持“兴业银行交易流水”和“兴业银行交易明细”九列表格格式。";
    }

    private enum IcbcCorporateLayout
    {
        Unsupported,
        DebitCredit
    }

    private enum CcbCorporateLayout
    {
        Unsupported,
        PaperLedger,
        AccountDetail
    }

    private enum CibPersonalLayout
    {
        Unsupported,
        LegacyTransactionFlow,
        TransactionDetails
    }

    private static PdfExtractedDocument ExtractDocument(string path, bool includePositionedWords)
    {
        return ExtractDocumentCore(path, includePositionedWords, includeTableCells: false);
    }

    private static PdfExtractedDocument ExtractDocumentCore(
        string path,
        bool includePositionedWords,
        bool includeTableCells)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidDataException("PDF 文件路径为空。");
        }

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF 文件不存在。", path);
        }

        var extracted = new PdfExtractedDocument();

        try
        {
            using var document = PdfDocument.Open(path, new ParsingOptions { Passwords = [""] });
            extracted.PageCount = document.NumberOfPages;

            foreach (var page in document.GetPages())
            {
                string text;
                try
                {
                    text = ContentOrderTextExtractor.GetText(page);
                }
                catch (Exception ex)
                {
                    text = page.Text;
                    extracted.Issues.Add(new PdfImportIssue
                    {
                        Severity = PdfImportIssueSeverity.Warning,
                        PageNumber = page.Number,
                        Message = $"第 {page.Number} 页按阅读顺序提取失败，已尝试使用原始文本顺序：{ex.Message}"
                    });
                }

                var pageLines = SplitLines(text).ToList();
                for (var index = 0; index < pageLines.Count; index++)
                {
                    extracted.Lines.Add(new PdfTextLine(page.Number, index + 1, pageLines[index]));
                }

                if (!includePositionedWords)
                {
                    continue;
                }

                try
                {
                    foreach (var word in page.GetWords())
                    {
                        var bounds = word.BoundingBox;
                        extracted.Words.Add(new PdfTextWord(
                            page.Number,
                            word.Text,
                            bounds.Left,
                            bounds.Right,
                            page.Height - bounds.Top,
                            page.Height - bounds.Bottom));
                    }

                    foreach (var letter in page.Letters)
                    {
                        var bounds = letter.BoundingBox;
                        extracted.Characters.Add(new PdfTextWord(
                            page.Number,
                            letter.Value,
                            bounds.Left,
                            bounds.Right,
                            page.Height - bounds.Top,
                            page.Height - bounds.Bottom));
                    }

                    if (!includeTableCells)
                    {
                        continue;
                    }

                    var firstPageCellIndex = extracted.TableCells.Count;
                    foreach (var pathItem in page.Paths)
                    {
                        var addedSubpath = false;
                        for (var subpathIndex = 0; subpathIndex < pathItem.Count; subpathIndex++)
                        {
                            var subpathBounds = pathItem[subpathIndex].GetBoundingRectangle();
                            if (subpathBounds is not { } subpathRectangle
                                || subpathRectangle.Width < 3d
                                || subpathRectangle.Height < 3d)
                            {
                                continue;
                            }

                            extracted.TableCells.Add(new PdfTableCellBox(
                                page.Number,
                                subpathRectangle.Left,
                                subpathRectangle.Right,
                                page.Height - subpathRectangle.Top,
                                page.Height - subpathRectangle.Bottom));
                            addedSubpath = true;
                        }

                        if (addedSubpath)
                        {
                            continue;
                        }

                        var bounds = pathItem.GetBoundingRectangle();
                        if (bounds is not { } rectangle
                            || rectangle.Width < 3d
                            || rectangle.Height < 3d)
                        {
                            continue;
                        }

                        extracted.TableCells.Add(new PdfTableCellBox(
                            page.Number,
                            rectangle.Left,
                            rectangle.Right,
                            page.Height - rectangle.Top,
                            page.Height - rectangle.Bottom));
                    }

                    if (extracted.TableCells.Count - firstPageCellIndex <= 1)
                    {
                        extracted.TableCells.AddRange(ReconstructPdfTableCells(page.Paths, page.Number, page.Height));
                    }

                    if (extracted.Images.Count == 0)
                    {
                        foreach (var image in page.GetImages()
                            .Where(item => item.WidthInSamples >= 200 && item.HeightInSamples >= 200)
                            .OrderByDescending(item => item.WidthInSamples * item.HeightInSamples))
                        {
                            if (!image.TryGetPng(out var pngData))
                            {
                                continue;
                            }

                            var bounds = image.BoundingBox;
                            extracted.Images.Add(new PdfEmbeddedImage(
                                page.Number,
                                bounds.Left,
                                bounds.Right,
                                page.Height - bounds.Top,
                                page.Height - bounds.Bottom,
                                image.WidthInSamples,
                                image.HeightInSamples,
                                pngData));
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    extracted.Issues.Add(new PdfImportIssue
                    {
                        Severity = PdfImportIssueSeverity.Warning,
                        PageNumber = page.Number,
                        Message = $"第 {page.Number} 页按坐标提取文字失败，已继续使用普通文本解析：{ex.Message}"
                    });
                }
            }
        }
        catch (PdfDocumentEncryptedException ex)
        {
            throw new InvalidDataException("PDF 文件已加密，当前无法无密码读取文字。请提供无密码版本或该 PDF 的打开密码后再导入。", ex);
        }
        catch (Exception ex) when (ex is not InvalidDataException and not FileNotFoundException)
        {
            throw new InvalidDataException($"PDF 读取失败：{ex.Message}", ex);
        }

        if (extracted.Lines.Count == 0)
        {
            extracted.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Error,
                Message = "没有从 PDF 中提取到文字。当前版本先支持文字型 PDF，扫描图片型 PDF 需要后续增加 OCR。"
            });
        }

        return extracted;
    }

    private static IReadOnlyList<PdfTableCellBox> ReconstructPdfTableCells(
        IEnumerable<PdfPath> paths,
        int pageNumber,
        double pageHeight)
    {
        var verticalSegments = new List<PdfLineSegment>();
        var horizontalSegments = new List<PdfLineSegment>();
        foreach (var path in paths)
        {
            var pathBounds = path.GetBoundingRectangle();
            if (pathBounds is { } rectangle)
            {
                if (rectangle.Width <= 2d && rectangle.Height >= 3d)
                {
                    var x = (rectangle.Left + rectangle.Right) / 2d;
                    verticalSegments.Add(new PdfLineSegment(x, rectangle.Bottom, x, rectangle.Top));
                }
                else if (rectangle.Height <= 2d && rectangle.Width >= 3d)
                {
                    var y = (rectangle.Bottom + rectangle.Top) / 2d;
                    horizontalSegments.Add(new PdfLineSegment(rectangle.Left, y, rectangle.Right, y));
                }
            }

            for (var subpathIndex = 0; subpathIndex < path.Count; subpathIndex++)
            {
                foreach (var command in path[subpathIndex].Commands)
                {
                    if (command is not PdfSubpath.Line line)
                    {
                        continue;
                    }

                    var segment = new PdfLineSegment(line.From.X, line.From.Y, line.To.X, line.To.Y);
                    if (Math.Abs(segment.X1 - segment.X2) <= 0.5d && Math.Abs(segment.Y1 - segment.Y2) >= 3d)
                    {
                        verticalSegments.Add(segment);
                    }
                    else if (Math.Abs(segment.Y1 - segment.Y2) <= 0.5d && Math.Abs(segment.X1 - segment.X2) >= 3d)
                    {
                        horizontalSegments.Add(segment);
                    }
                }
            }
        }

        if (verticalSegments.Count < 2 || horizontalSegments.Count < 2)
        {
            return [];
        }

        var yCoordinates = ClusterPdfCoordinates(horizontalSegments.Select(item => (item.Y1 + item.Y2) / 2d));
        var cells = new List<PdfTableCellBox>();
        for (var yIndex = 0; yIndex < yCoordinates.Count - 1; yIndex++)
        {
            var bottom = yCoordinates[yIndex];
            var top = yCoordinates[yIndex + 1];
            if (top - bottom < 3d)
            {
                continue;
            }

            var rowXCoordinates = RemoveNearDuplicatePdfCoordinates(
                ClusterPdfCoordinates(verticalSegments
                    .Where(item => Math.Min(item.Y1, item.Y2) <= bottom + 0.75d
                        && Math.Max(item.Y1, item.Y2) >= top - 0.75d)
                    .Select(item => (item.X1 + item.X2) / 2d)),
                3d);
            for (var xIndex = 0; xIndex < rowXCoordinates.Count - 1; xIndex++)
            {
                var left = rowXCoordinates[xIndex];
                var right = rowXCoordinates[xIndex + 1];
                if (right - left < 3d
                    || !HasCoveringPdfVertical(verticalSegments, left, bottom, top)
                    || !HasCoveringPdfVertical(verticalSegments, right, bottom, top)
                    || !HasCoveringPdfHorizontal(horizontalSegments, bottom, left, right)
                    || !HasCoveringPdfHorizontal(horizontalSegments, top, left, right))
                {
                    continue;
                }

                cells.Add(new PdfTableCellBox(
                    pageNumber,
                    left,
                    right,
                    pageHeight - top,
                    pageHeight - bottom));
            }
        }

        return cells;
    }

    private static List<double> ClusterPdfCoordinates(IEnumerable<double> values)
    {
        var result = new List<double>();
        foreach (var value in values.OrderBy(item => item))
        {
            if (result.Count == 0 || Math.Abs(result[^1] - value) > 0.75d)
            {
                result.Add(value);
            }
            else
            {
                result[^1] = (result[^1] + value) / 2d;
            }
        }

        return result;
    }

    private static List<double> RemoveNearDuplicatePdfCoordinates(IReadOnlyList<double> values, double minimumGap)
    {
        var result = new List<double>();
        foreach (var value in values)
        {
            if (result.Count == 0 || value - result[^1] >= minimumGap)
            {
                result.Add(value);
            }
        }

        return result;
    }

    private static bool HasCoveringPdfVertical(
        IEnumerable<PdfLineSegment> segments,
        double x,
        double bottom,
        double top)
    {
        return segments.Any(item => Math.Abs((item.X1 + item.X2) / 2d - x) <= 0.75d
            && Math.Min(item.Y1, item.Y2) <= bottom + 0.75d
            && Math.Max(item.Y1, item.Y2) >= top - 0.75d);
    }

    private static bool HasCoveringPdfHorizontal(
        IEnumerable<PdfLineSegment> segments,
        double y,
        double left,
        double right)
    {
        return segments.Any(item => Math.Abs((item.Y1 + item.Y2) / 2d - y) <= 0.75d
            && Math.Min(item.X1, item.X2) <= left + 0.75d
            && Math.Max(item.X1, item.X2) >= right - 0.75d);
    }

    private static PdfImportResult ParseSpecializedBankPdf(
        string path,
        Bank bank,
        BankUser bankUser,
        PdfExtractedDocument document,
        PdfImportTarget target)
    {
        var result = CreateResult(path, bank, target, document, bankUser);
        var parsedUser = bank.Name switch
        {
            "中行" => ParseBocPdf(bank, bankUser, document, result),
            "工行" => ParseIcbcPdf(bank, bankUser, document, result),
            "建行" => ParseCcbPdf(bank, bankUser, document, result),
            "民生" => ParseCmbcPdf(bank, bankUser, document, result),
            "农行" => ParseAbcPdf(bank, bankUser, document, result),
            "交行" => ParseBocomPersonalPdf(bank, bankUser, document, result),
            "招行" => ParseCmbPersonalPdf(bank, bankUser, document, result),
            "平安" => ParsePingAnPdf(bank, bankUser, document, result),
            "浦发" => ParseSpdbPdf(bank, bankUser, document, result),
            "兴业" => ParseCibPdf(bank, bankUser, document, result),
            "邮政" => ParsePsbcPdf(bank, bankUser, document, result),
            "中信" => ParseCiticPdf(bank, bankUser, document, result),
            "光大" => ParseEverbrightPdf(bank, bankUser, document, result),
            "广发" => ParseCgbPdf(bank, bankUser, document, result),
            "华夏" => ParseHuaxiaPdf(bank, bankUser, document, result),
            "微信" => ParseWechatPdf(bank, bankUser, document, result),
            "支付宝" => ParseAlipayPdf(bank, bankUser, document, result),
            "浦发对公" => ParseSpdbCorporatePdf(bank, bankUser, document, result),
            "兴业对公" => ParseCibCorporatePdf(bank, bankUser, document, result),
            "招行对公" => ParseCmbCorporatePdf(bank, bankUser, document, result),
            "中行对公" => ParseBocCorporatePdf(bank, bankUser, document, result),
            "中信对公" => ParseCiticCorporatePdf(bank, bankUser, document, result),
            "工行对公" => ParseIcbcCorporatePdf(bank, bankUser, document, result),
            "光大对公" => ParseEverbrightCorporatePdf(bank, bankUser, document, result),
            "建行对公" => ParseCcbCorporatePdf(bank, bankUser, document, result),
            "邮政对公" => ParsePsbcCorporatePdf(bank, bankUser, document, result),
            "交行对公" => ParseBocomCorporatePdf(bank, bankUser, document, result),
            "民生对公" => ParseCmbcCorporatePdf(bank, bankUser, document, result),
            "农行对公" => ParseAbcCorporatePdf(bank, bankUser, document, result),
            _ => false
        };

        TryImportChapterCode(bankUser, bank, document, result.FlowRecords);

        NormalizeImportedUser(bankUser, bank);
        if (parsedUser && HasUsefulUserData(bankUser))
        {
            result.Users.Add(bankUser);
        }
        else
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Info,
                Message = "PDF 中未识别到完整用户信息，将保留当前用户资料。"
            });
        }

        foreach (var record in result.FlowRecords)
        {
            record.IsDocumentImported = true;
            PdfImportTabularMapper.NormalizeImportedFlowRecord(record, bank, bankUser);
            if (bank.Name == "工行")
            {
                NormalizeIcbcImportedCounterpartyFields(record);
            }
            if (bank.Name == "招行对公")
            {
                StripCmbCorporatePageArtifacts(record);
            }
        }

        FillMissingPdfRecordTimes(result.FlowRecords, bank);
        EnsureSystemGeneratedSerialNumbers(result.FlowRecords, bank, bankUser);
        FlowRecordChronologicalOrder.SortInPlace(result.FlowRecords);
        if (string.Equals(bank.Name, "建行对公", StringComparison.Ordinal)
            && GetCcbCorporateLayout(BuildTemplateSignatureText(document)) == CcbCorporateLayout.AccountDetail)
        {
            ValidateCcbCorporateAccountDetailBalances(result.FlowRecords);
        }
        ReindexFlowRecords(result.FlowRecords);
        if (bank.Name == "微信")
        {
            AddWechatUnresolvedDirectionIssues(result);
        }
        if (target == PdfImportTarget.BankUsers && result.Users.Count == 0 && !result.HasBlockingErrors)
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Error,
                Message = $"没有识别到可导入的用户信息。请确认 PDF 是当前银行的{bank.GetBankType()}流水模板。"
            });
        }

        if (target != PdfImportTarget.BankUsers && result.FlowRecords.Count == 0 && !result.HasBlockingErrors)
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Error,
                Message = $"已识别为{bank.Name}{bank.GetBankType()} PDF 模板，但没有解析到可导入的流水明细。"
            });
        }

        return result;
    }

    private static void TryImportChapterCode(
        BankUser user,
        Bank bank,
        PdfExtractedDocument document,
        IReadOnlyList<FlowRecord> records)
    {
        if (!string.IsNullOrWhiteSpace(user.ChapterCode))
        {
            return;
        }

        var excludedValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddExcludedUserValues(user, excludedValues);
        foreach (var record in records)
        {
            AddChapterCodeExclusion(excludedValues, record.Account);
            AddChapterCodeExclusion(excludedValues, record.OppositeAccount);
            AddChapterCodeExclusion(excludedValues, record.SerialNum);
            AddChapterCodeExclusion(excludedValues, record.VoucherNum);
            AddChapterCodeExclusion(excludedValues, record.OperatorNum);
        }

        var candidates = document.Lines
            .Select(line => new
            {
                Line = line,
                Value = Regex.Replace(CleanPdfValue(line.Text), @"\s+", string.Empty)
            })
            .Where(item => Regex.IsMatch(item.Value, @"^(?=.*[A-Za-z])(?=.*\d)[A-Za-z0-9]{6,20}$"))
            .Where(item => !item.Value.StartsWith("JYLS", StringComparison.OrdinalIgnoreCase))
            .Where(item => !excludedValues.Contains(item.Value))
            .ToList();

        var scoredCandidates = candidates
            .GroupBy(item => item.Value, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Value = group.First().Value,
                Score = ScoreChapterCodeCandidate(group.Select(item => item.Line).ToList(), document.Lines)
            })
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Value.Length)
            .ToList();
        var selected = scoredCandidates.FirstOrDefault(item => item.Score >= 100);
        if (selected is null
            && scoredCandidates.Count == 1
            && AllowsStandaloneChapterCode(bank.Name))
        {
            selected = scoredCandidates[0];
        }

        if (selected is not null)
        {
            SetUserNamed(user, bank, "章内编码", selected.Value);
        }
    }

    private static bool AllowsStandaloneChapterCode(string bankName)
    {
        return bankName is not ("建行" or "农行" or "广发" or "微信" or "支付宝" or "浦发对公");
    }

    private static int ScoreChapterCodeCandidate(
        IReadOnlyList<PdfTextLine> occurrences,
        IReadOnlyList<PdfTextLine> lines)
    {
        var first = occurrences[0];
        var distinctPages = occurrences
            .Select(item => item.PageNumber)
            .Distinct()
            .Count();
        var score = distinctPages > 1 || occurrences.Count > 1 ? 40 : 0;
        var nearSealLabel = lines.Any(line =>
            line.PageNumber == first.PageNumber
            && Math.Abs(line.LineNumber - first.LineNumber) <= 4
            && Regex.IsMatch(line.Text, "印章|专用章|业务章|回单章"));
        if (nearSealLabel)
        {
            score += 100;
        }

        return score;
    }

    private static void AddExcludedUserValues(BankUser user, ISet<string> excludedValues)
    {
        foreach (var property in typeof(BankUser).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType != typeof(string)
                || property.GetIndexParameters().Length != 0
                || property.Name == nameof(BankUser.ChapterCode))
            {
                continue;
            }

            AddChapterCodeExclusion(excludedValues, property.GetValue(user) as string);
        }

        foreach (var value in user.ExtraFields.Values)
        {
            AddChapterCodeExclusion(excludedValues, value);
        }
    }

    private static void AddChapterCodeExclusion(ISet<string> excludedValues, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            excludedValues.Add(Regex.Replace(CleanPdfValue(value), @"\s+", string.Empty));
        }
    }

    private static bool ParseBocPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = line.Text;
            var rangeMatch = Regex.Match(text, @"交易区间：\s*(?<start>\d{4}-\d{2}-\d{2})\s*至\s*(?<end>\d{4}-\d{2}-\d{2})\s+客户姓名：\s*(?<name>\S+)");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", rangeMatch.Groups["end"].Value);
                SetUserNamed(user, bank, "客户姓名", rangeMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var cardMatch = Regex.Match(text, @"借记卡号：\s*(?<card>\S+)");
            if (cardMatch.Success)
            {
                SetUserNamed(user, bank, "借记卡号", cardMatch.Groups["card"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"账号：\s*(?<account>\S+).*按收支筛选：\s*(?<income>\S+).*按币种筛选：\s*(?<currency>\S+).*打印时间：\s*(?<print>.+)$");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "按收支筛选", accountMatch.Groups["income"].Value);
                SetUserNamed(user, bank, "按货币筛选", accountMatch.Groups["currency"].Value);
                SetUserNamed(user, bank, "打印日期", NormalizePdfPrintTime(accountMatch.Groups["print"].Value));
                parsedUser = true;
            }
        }

        parsedUser |= ApplyBocHeaderUserInfo(bank, user, lines.Take(80));

        var positionedRecords = new List<FlowRecord>();
        foreach (var row in BuildPositionedRows(
            document.Words,
            BocPersonalElectronicColumns,
            IsBocPositionedHeaderWord,
            IsBocPositionedFooterWord,
            @"^\d{4}-\d{2}-\d{2}$",
            100,
            0))
        {
            if (TryParseBocPositionedRecord(row, bank, user, out var record))
            {
                positionedRecords.Add(record);
            }
        }

        if (positionedRecords.Count > 0)
        {
            result.FlowRecords.AddRange(positionedRecords);
            return parsedUser;
        }

        foreach (var group in GroupLinesByStart(lines, IsBocRecordStart, IsBocIgnoredLine))
        {
            if (TryParseBocRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该中行流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ApplyBocHeaderUserInfo(Bank bank, BankUser user, IEnumerable<PdfTextLine> lines)
    {
        var headerText = string.Concat(lines.Select(line => line.Text));
        var matched = false;

        var rangeMatch = Regex.Match(headerText, @"交易区间[：:]\s*(?<start>\d{4}-\d{2}-\d{2})\s*至\s*(?<end>\d{4}-\d{2}-\d{2})");
        if (rangeMatch.Success)
        {
            SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
            SetUserNamed(user, bank, "终止日期", rangeMatch.Groups["end"].Value);
            matched = true;
        }

        var cardMatch = Regex.Match(headerText, @"借记卡号[：:]\s*(?<card>\d{8,})");
        if (cardMatch.Success)
        {
            var cardNumber = cardMatch.Groups["card"].Value;
            user.CardNo = cardNumber;
            SetUserNamed(user, bank, "借记卡号", cardNumber);
            matched = true;
        }

        var accountMatch = Regex.Match(headerText, @"账号[：:]\s*(?<account>\d{8,})");
        if (accountMatch.Success)
        {
            var accountNumber = accountMatch.Groups["account"].Value;
            user.AccountNo = accountNumber;
            SetUserNamed(user, bank, "账号", accountNumber);
            matched = true;
        }

        var nameMatch = Regex.Match(headerText, @"客户姓名[：:]\s*(?<name>.+?)(?=借方发生数[：:]|按收支筛选[：:]|贷方发生数[：:]|按币种筛选[：:]|页数[：:]|行数[：:]|打印时间[：:]|借记卡号[：:]|账号[：:]|记账日期)");
        if (nameMatch.Success)
        {
            var accountName = CleanPdfValue(nameMatch.Groups["name"].Value);
            if (!string.IsNullOrWhiteSpace(accountName))
            {
                user.AccountName = accountName;
                SetUserNamed(user, bank, "客户姓名", accountName);
                matched = true;
            }
        }

        var incomeMatch = Regex.Match(headerText, @"按收支筛选[：:]\s*(?<income>全部|收入|支出)");
        if (incomeMatch.Success)
        {
            SetUserNamed(user, bank, "按收支筛选", incomeMatch.Groups["income"].Value);
            matched = true;
        }

        var currencyMatch = Regex.Match(headerText, @"按币种筛选[：:]\s*(?<currency>全部|人民币|RMB)");
        if (currencyMatch.Success)
        {
            SetUserNamed(user, bank, "按货币筛选", currencyMatch.Groups["currency"].Value);
            matched = true;
        }

        var printMatch = Regex.Match(headerText, @"打印时间[：:]\s*(?<print>\d{4}/\d{2}/\d{2}\s*\d{2}:\d{2}:\d{2})");
        if (printMatch.Success)
        {
            SetUserNamed(user, bank, "打印日期", NormalizePdfPrintTime(printMatch.Groups["print"].Value));
            matched = true;
        }

        return matched;
    }

    private static bool ParseIcbcPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var accountNumber = string.Empty;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var match = Regex.Match(
                line.Text,
                @"卡号[：:]?\s*(?<card>\d+)\s*户名[：:]?\s*(?<name>\S+)\s*起止日期[：:]?\s*(?<start>\d{4}-\d{2}-\d{2})(?:\s*[—–-]?\s*)(?<end>\d{4}-\d{2}-\d{2})");
            if (!match.Success)
            {
                continue;
            }

            var cardNumber = CleanPdfValue(match.Groups["card"].Value);
            var accountName = CleanPdfValue(match.Groups["name"].Value);
            var startDate = match.Groups["start"].Value;
            var endDate = match.Groups["end"].Value;

            // ICBC uses both a card number in the statement header and an account
            // number in its transaction table. Persist the header fields directly
            // so a user-defined column layout cannot change their fixed mappings.
            user.CardNo = cardNumber;
            user.AccountName = accountName;
            user.StartDate = ParseDateTimeOrNull(startDate) ?? user.StartDate;
            user.EndDate = ParseDateTimeOrNull(endDate) ?? user.EndDate;
            SetUserNamed(user, bank, "卡号", cardNumber);
            SetUserNamed(user, bank, "户名", accountName);
            SetUserNamed(user, bank, "起始日期", startDate);
            SetUserNamed(user, bank, "截止日期", endDate);
            parsedUser = true;
            break;
        }

        foreach (var group in GroupIcbcRecords(lines))
        {
            if (TryParseIcbcRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
                accountNumber = FirstNotBlank(accountNumber, record.Account);
            }
            else
            {
                AddParseWarning(result, group, "该工行流水行未能按专用模板解析。");
            }
        }

        // ICBC statements show the card number in the header and the actual account
        // number in the transaction table. They must remain separate user fields.
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            user.AccountNo = accountNumber;
            SetUserNamed(user, bank, "账号", accountNumber);
        }

        return parsedUser;
    }

    private static bool ParseCcbPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var match = Regex.Match(line.Text, @"卡号/账号:(?<card>\S+)\s+客户名称:(?<name>\S+)\s+币别:(?<currency>\S+)\s+钞汇:(?<cash>\S+)\s+起止日期:(?<start>\d{8})-(?<end>\d{8})");
            if (!match.Success)
            {
                continue;
            }

            SetUserNamed(user, bank, "卡号", match.Groups["card"].Value);
            SetUserNamed(user, bank, "户名", match.Groups["name"].Value);
            SetUserNamed(user, bank, "起始日期", match.Groups["start"].Value);
            SetUserNamed(user, bank, "终止日期", match.Groups["end"].Value);
            SetUserNamed(user, bank, "币种", match.Groups["currency"].Value);
            user["钞汇"] = CleanPdfValue(match.Groups["cash"].Value);
            parsedUser = true;
        }

        foreach (var line in lines.TakeLast(160))
        {
            var printMatch = Regex.Match(line.Text, @"生成时间[：:]\s*(?<time>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (printMatch.Success)
            {
                SetUserNamed(user, bank, "打印时间", NormalizePdfPrintTime(printMatch.Groups["time"].Value));
                break;
            }
        }

        var stampCode = lines
            .Where(line => line.LineNumber == 1)
            .Select(line => CleanPdfValue(line.Text))
            .Where(text => Regex.IsMatch(text, @"^[A-Za-z0-9]{8,32}$"))
            .GroupBy(text => text, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault(group => group.Count() > 1)?.Key;
        if (!string.IsNullOrWhiteSpace(stampCode))
        {
            SetUserNamed(user, bank, "章内编码", stampCode);
        }

        foreach (var group in GroupCcbRecords(lines))
        {
            if (TryParseCcbRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该建行流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParseCmbcPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var headerMatch = Regex.Match(line.Text, @"客户姓名:(?<name>\S+)\s+客户账号:(?<card>\S+)\s+产品名称:(?<product>\S+)\s+币\s*种:(?<currency>\S+)\s+钞汇标志:(?<cash>\S+)");
            if (headerMatch.Success)
            {
                SetUserNamed(user, bank, "姓名", headerMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "卡号", headerMatch.Groups["card"].Value);
                SetUserNamed(user, bank, "币种", headerMatch.Groups["currency"].Value);
                SetUserNamed(user, bank, "钞汇标志", headerMatch.Groups["cash"].Value);
                user["产品名称"] = CleanPdfValue(headerMatch.Groups["product"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(line.Text, @"开户机构:(?<branch>.+?)\s+账户账号:(?<account>\S+)\s+起止日期:(?<start>\d{4}/\d{2}/\d{2})-(?<end>\d{4}/\d{2}/\d{2}).*证件号码:(?<id>\S+)");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "开户机构", accountMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "账户账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "起始日期", accountMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", accountMatch.Groups["end"].Value);
                SetUserNamed(user, bank, "证件号", accountMatch.Groups["id"].Value);
                parsedUser = true;
            }
        }

        foreach (var line in lines.TakeLast(160))
        {
            var printMatch = Regex.Match(
                CleanPdfValue(line.Text),
                @"(?:打印渠道[：:]\s*(?<channel>.*?)\s+)?打印柜员[：:]\s*(?<operator>\S+)\s+打印时间[：:]\s*(?<time>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (printMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", printMatch.Groups["time"].Value);
                SetUserNamed(user, bank, "活期一本通", printMatch.Groups["operator"].Value);
                break;
            }
        }

        foreach (var group in GroupCmbcRecords(lines))
        {
            if (TryParseCmbcRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该民生流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParseAbcPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var nameMatch = Regex.Match(line.Text, @"户名：(?<name>\S+)\s+账户：(?<account>\S+)");
            if (nameMatch.Success)
            {
                SetUserNamed(user, bank, "姓名", nameMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "卡号", nameMatch.Groups["account"].Value);
                parsedUser = true;
            }

            var labeledName = GetAbcHeaderValue(text, "户名");
            var labeledAccount = GetAbcHeaderValue(text, "账户");
            if (!string.IsNullOrWhiteSpace(labeledName) || !string.IsNullOrWhiteSpace(labeledAccount))
            {
                SetUserNamed(user, bank, "姓名", labeledName);
                SetUserNamed(user, bank, "卡号", labeledAccount);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(line.Text, @"币种：(?<currency>\S+)\s+汇钞标识：(?<cash>\S+)");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "货币", currencyMatch.Groups["currency"].Value);
                user["汇钞标识"] = CleanPdfValue(currencyMatch.Groups["cash"].Value);
                parsedUser = true;
            }

            var labeledCurrency = GetAbcHeaderValue(text, "币种");
            var labeledCash = GetAbcHeaderValue(text, "汇钞标识");
            if (!string.IsNullOrWhiteSpace(labeledCurrency) || !string.IsNullOrWhiteSpace(labeledCash))
            {
                SetUserNamed(user, bank, "货币", labeledCurrency);
                user["汇钞标识"] = CleanPdfValue(labeledCash);
                parsedUser = true;
            }

            var rangeMatch = Regex.Match(line.Text, @"起止日期：(?<start>\d{8})-(?<end>\d{8})\s+电子流水号：(?<serial>\S+)");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "开始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "结束日期", rangeMatch.Groups["end"].Value);
                SetUserNamed(user, bank, "流水号", rangeMatch.Groups["serial"].Value);
                parsedUser = true;
            }

            var labeledRange = GetAbcHeaderValue(text, "起止日期");
            var labeledSerial = GetAbcHeaderValue(text, "电子流水号");
            var labeledRangeMatch = Regex.Match(labeledRange, @"^(?<start>\d{8})-(?<end>\d{8})$");
            if (labeledRangeMatch.Success || !string.IsNullOrWhiteSpace(labeledSerial))
            {
                if (labeledRangeMatch.Success)
                {
                    SetUserNamed(user, bank, "开始日期", labeledRangeMatch.Groups["start"].Value);
                    SetUserNamed(user, bank, "结束日期", labeledRangeMatch.Groups["end"].Value);
                }

                SetUserNamed(user, bank, "流水号", labeledSerial);
                parsedUser = true;
            }
        }

        var positionedRows = BuildPositionedRows(
            document.Words,
            AbcPersonalColumns,
            IsAbcPersonalHeaderWord,
            IsAbcPersonalFooterWord,
            @"^\d{8}$",
            86,
            112,
            CleanAbcPersonalFieldValue,
            JoinAbcPersonalPositionedCellWords);
        var positionedRecords = new List<FlowRecord>(positionedRows.Count);
        foreach (var row in positionedRows)
        {
            if (TryParseAbcPositionedRecord(row, bank, user, out var record))
            {
                positionedRecords.Add(record);
            }
        }

        if (positionedRows.Count > 0 && positionedRecords.Count == positionedRows.Count)
        {
            result.FlowRecords.AddRange(positionedRecords);
        }
        else
        {
            var recordLines = SplitAbcEmbeddedRecordLines(lines);
            foreach (var group in GroupLinesByStart(recordLines, IsAbcRecordStart, IsAbcIgnoredLine))
            {
                if (TryParseAbcRecord(group, bank, user, out var record))
                {
                    result.FlowRecords.Add(record);
                }
                else
                {
                    AddParseWarning(result, group, "该农行流水行未能按专用模板解析。");
                }
            }
        }

        if (lines.Any(item => item.Text.Contains("可能导致数据缺失", StringComparison.Ordinal)))
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Warning,
                Message = "农行 PDF 原文提示该交易明细可能存在数据缺失，请在预览中重点核对流水完整性。"
            });
        }

        return parsedUser;
    }

    private static bool ParsePingAnPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines)
        {
            var text = CleanPdfValue(line.Text);
            var listMatch = Regex.Match(text, @"^(?<list>JYLS\S+)\s+(?<print>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})$");
            if (listMatch.Success)
            {
                SetUserNamed(user, bank, "清单编号", listMatch.Groups["list"].Value);
                SetUserNamed(user, bank, "打印日期", listMatch.Groups["print"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"^(?<name>\S+)\s+(?<account>\d{10,})\s+(?<deposit>\S+)$");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "户名", accountMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "卡号", accountMatch.Groups["account"].Value);
                user["存款类型"] = CleanPdfValue(accountMatch.Groups["deposit"].Value);
                parsedUser = true;
            }

            var branchMatch = Regex.Match(text, @"^(?<currency>RMB|人民币)\s+(?<open>.+?)\s+(?<accept>平安银行.+)$");
            if (branchMatch.Success)
            {
                SetUserNamed(user, bank, "币种", branchMatch.Groups["currency"].Value);
                SetUserNamed(user, bank, "开户网点", branchMatch.Groups["open"].Value);
                SetUserNamed(user, bank, "受理行", branchMatch.Groups["accept"].Value);
                SetUserNamed(user, bank, "打印网点", branchMatch.Groups["accept"].Value);
                parsedUser = true;
            }

            var rangeMatch = Regex.Match(text, @"^(?<start>\d{8})\s*-\s*(?<end>\d{8})\s+(?<scope>.+)$");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", rangeMatch.Groups["end"].Value);
                user["明细范围"] = CleanPdfValue(rangeMatch.Groups["scope"].Value);
                parsedUser = true;
            }
        }

        if (document.Words.Count > 0)
        {
            foreach (var row in BuildPositionedRows(
                document.Words.Where(word => !IsPingAnWatermarkWord(word)).ToList(),
                PingAnPersonalColumns,
                IsPingAnPositionedHeaderWord,
                IsPingAnPositionedFooterWord,
                @"^\d+$",
                70,
                70))
            {
                if (TryParsePingAnPositionedRecord(row, bank, user, out var record))
                {
                    result.FlowRecords.Add(record);
                }
            }

            return parsedUser;
        }

        foreach (var group in GroupLinesByStart(lines, IsPingAnRecordStart, IsPingAnIgnoredLine))
        {
            if (TryParsePingAnRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该平安流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParseSpdbPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var englishNameMatch = Regex.Match(
                text,
                @"Name:\s*(?<name>[A-Za-z][A-Za-z\s.'-]*?)(?:\s+Account\s+No\s*:|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (englishNameMatch.Success)
            {
                SetUserNamed(user, bank, "\u59D3\u540D\u62FC\u97F3", englishNameMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"户名:\s*(?<name>.+?)\s+账号:\s*(?<account>\S+)\s+起止日期:\s*(?<start>\d{8})-(?<end>\d{8})");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "姓名", accountMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "卡号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "主卡卡号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "起始日期", accountMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", accountMatch.Groups["end"].Value);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"币种:\s*(?<currency>\S+)\s+钞汇标志:\s*(?<cash>\S+)\s+交易类型:\s*(?<type>\S+)");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", currencyMatch.Groups["currency"].Value);
                SetUserNamed(user, bank, "钞汇", currencyMatch.Groups["cash"].Value);
                user["交易类型"] = CleanPdfValue(currencyMatch.Groups["type"].Value);
                parsedUser = true;
            }
        }

        var positionedRows = BuildPositionedRowsWithTopLead(
            document.Words,
            SpdbPersonalColumns,
            IsSpdbPersonalHeaderWord,
            IsSpdbPersonalFooterWord,
            @"^\d{8}$",
            130,
            203,
            2);
        foreach (var row in positionedRows)
        {
            if (TryParseSpdbPositionedRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        if (result.FlowRecords.Count > 0)
        {
            return parsedUser;
        }

        foreach (var group in GroupLinesByStart(lines, IsSpdbRecordStart, IsSpdbIgnoredLine))
        {
            if (TryParseSpdbRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该浦发流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParseCibPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines)
        {
            var text = CleanPdfValue(line.Text);
            var rangeMatch = Regex.Match(text, @"^(?<start>\d{4}-\d{2}-\d{2})-(?<end>\d{4}-\d{2}-\d{2})$");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "开始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "结束日期", rangeMatch.Groups["end"].Value);
                parsedUser = true;
            }

            var nameMatch = Regex.Match(text, @"^户\s*名\s*[:：]\s*(?<name>.+)$");
            if (nameMatch.Success)
            {
                SetUserNamed(user, bank, "姓名", nameMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"^账\s*号\s*[:：]\s*(?<account>.+)$");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "卡号", accountMatch.Groups["account"].Value);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"^币\s*种\s*[:：]\s*(?<currency>.+)$");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", currencyMatch.Groups["currency"].Value);
                parsedUser = true;
            }

            var typeMatch = Regex.Match(text, @"^账户类型\s*[:：]\s*(?<type>.+)$");
            if (typeMatch.Success)
            {
                user["账户类型"] = CleanPdfValue(typeMatch.Groups["type"].Value);
                parsedUser = true;
            }

            var printMatch = Regex.Match(text, @"^打印日期\s*[:：]\s*(?<print>\d{4}-\d{2}-\d{2}\s+[\d.:]+)$");
            if (printMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", NormalizeBrokenDateTime(printMatch.Groups["print"].Value));
                parsedUser = true;
            }
        }

        var firstPageLines = lines
            .Where(line => line.PageNumber == 1)
            .Select(line => CleanPdfValue(line.Text))
            .ToList();
        var firstPageText = string.Join(' ', firstPageLines);
        var combinedUserMatch = Regex.Match(
            firstPageText,
            @"户\s*名\s*[:：]\s*(?<name>[\p{L}·]{1,80})\s+账户账号\s*[:：]\s*(?<account>[0-9*]{6,})");
        if (combinedUserMatch.Success)
        {
            SetUserNamed(user, bank, "姓名", combinedUserMatch.Groups["name"].Value);
            SetUserNamed(user, bank, "卡号", combinedUserMatch.Groups["account"].Value);
            parsedUser = true;
        }

        var combinedCurrencyMatch = firstPageLines
            .Select(line => Regex.Match(line, @"币\s*种\s*[:：]\s*(?<currency>\S+)"))
            .FirstOrDefault(match => match.Success);
        if (combinedCurrencyMatch is { Success: true })
        {
            SetUserNamed(user, bank, "币种", combinedCurrencyMatch.Groups["currency"].Value);
            parsedUser = true;
        }

        var combinedTypeMatch = firstPageLines
            .Select(line => Regex.Match(
                line,
                @"账户类型\s*[:：]\s*(?<type>.+?)(?=\s+(?:Account Type|收支类别|交易类型|转账金额区间)\s*[:：]|$)"))
            .FirstOrDefault(match => match.Success);
        if (combinedTypeMatch is { Success: true })
        {
            user["账户类型"] = CleanPdfValue(combinedTypeMatch.Groups["type"].Value);
            parsedUser = true;
        }

        var layout = GetCibPersonalLayout(document);
        var groups = layout == CibPersonalLayout.TransactionDetails
            ? GroupCibDetailsRecords(lines)
            : GroupCibRecords(lines);
        foreach (var group in groups)
        {
            var parsed = layout == CibPersonalLayout.TransactionDetails
                ? TryParseCibDetailsRecord(group, bank, user, out var record)
                : TryParseCibRecord(group, bank, user, out record);
            if (parsed)
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该兴业流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParsePsbcPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var match = Regex.Match(text, @"卡号/账号：(?<account>\S+)\s+开户行名称：(?<branch>.+?)\s+户名：(?<name>\S+)\s+起止日期：(?<start>\d{4}年\d{2}月\d{2}日)-(?<end>\d{4}年\d{2}月\d{2}日)");
            if (!match.Success)
            {
                continue;
            }

            SetUserNamed(user, bank, "卡号", match.Groups["account"].Value);
            SetUserNamed(user, bank, "户名", match.Groups["name"].Value);
            SetUserNamed(user, bank, "开户机构名称", match.Groups["branch"].Value);
            SetUserNamed(user, bank, "打印机构", match.Groups["branch"].Value);
            user.OpenBranch = CleanPdfValue(match.Groups["branch"].Value);
            SetUserNamed(user, bank, "开始日期", match.Groups["start"].Value);
            SetUserNamed(user, bank, "结束日期", match.Groups["end"].Value);
            parsedUser = true;
            break;
        }

        if (document.Words.Count > 0)
        {
            result.FlowRecords.AddRange(ParsePsbcPositionedRecords(bank, user, document.Words));
        }
        else
        {
            foreach (var group in GroupPsbcRecords(lines))
            {
                if (TryParsePsbcRecord(group, bank, user, out var record))
                {
                    result.FlowRecords.Add(record);
                }
                else
                {
                    AddParseWarning(result, group, "该邮政流水行未能按专用模板解析。");
                }
            }
        }

        if (lines.Any(item => item.Text.Contains("可能导致数据缺失", StringComparison.Ordinal)))
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Warning,
                Message = "邮政 PDF 原文提示该交易明细可能存在数据缺失，请在预览中重点核对流水完整性。"
            });
        }

        return parsedUser;
    }

    private static bool ParseCiticPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(120).Concat(lines.TakeLast(80)))
        {
            var text = CleanPdfValue(line.Text);
            var englishNameMatch = Regex.Match(
                text,
                @"Account\s+name\s*:\s*(?<name>[A-Za-z][A-Za-z\s.'-]*?)(?:\s+ID\s+type\b|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (englishNameMatch.Success)
            {
                SetUserNamed(user, bank, "\u5BA2\u6237\u82F1\u6587\u540D", englishNameMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var nameMatch = Regex.Match(text, @"户名：(?<name>.+?)\s+证件类型：(?<type>.+?)\s+证件号码：(?<id>\S+)");
            if (nameMatch.Success)
            {
                SetUserNamed(user, bank, "客户姓名", nameMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "证件编号", nameMatch.Groups["id"].Value);
                user["证件类型"] = CleanPdfValue(nameMatch.Groups["type"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"账号：(?<account>\S+)\s+时间段：(?<start>\d{8})-(?<end>\d{8})\s+开立日期：(?<print>\d{4}-\d{2}-\d{2})");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "起始日期", accountMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", accountMatch.Groups["end"].Value);
                SetUserNamed(user, bank, "打印日期", accountMatch.Groups["print"].Value);
                user["开立日期"] = CleanPdfValue(accountMatch.Groups["print"].Value);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"查询最低限额：(?<min>\S+)\s+币种：(?<currency>\S+)");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", currencyMatch.Groups["currency"].Value);
                user["查询最低限额"] = CleanPdfValue(currencyMatch.Groups["min"].Value);
                parsedUser = true;
            }

            var verifyMatch = Regex.Match(text, @"验证码：(?<code>\S+)");
            if (verifyMatch.Success)
            {
                SetUserNamed(user, bank, "验证码", verifyMatch.Groups["code"].Value);
                parsedUser = true;
            }
        }

        if (document.Words.Count > 0)
        {
            foreach (var row in BuildPositionedRows(
                         document.Words,
                         CiticPersonalColumns,
                         IsCiticPersonalHeaderWord,
                         IsCiticPersonalFooterWord,
                         @"^\d{8}$",
                         75,
                         0))
            {
                if (TryParseCiticPositionedRecord(row, bank, user, out var record))
                {
                    result.FlowRecords.Add(record);
                }
            }
        }
        else
        {
            foreach (var line in lines)
            {
                if (TryParseCiticRecord(line, bank, user, out var record))
                {
                    result.FlowRecords.Add(record);
                }
            }

            InferCiticMoneyDirections(result.FlowRecords);
        }

        return parsedUser;
    }

    private static bool ParseEverbrightPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var nameMatch = Regex.Match(text, @"客户姓名：(?<name>.+)$");
            if (nameMatch.Success)
            {
                SetUserNamed(user, bank, "姓名", nameMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"发卡/折机构：(?<branch>.+?)\s+客户账号：(?<account>\S+)");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "发卡行", accountMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "开户行", accountMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "卡号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "客户账号", accountMatch.Groups["account"].Value);
                parsedUser = true;
            }

            var dateMatch = Regex.Match(text, @"下载日期：(?<print>\d{8}\s+\d{2}:\d{2}:\d{2})\s+对账日期：(?<start>\d{8})-(?<end>\d{8})");
            if (dateMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", NormalizePdfPrintTime(dateMatch.Groups["print"].Value));
                SetUserNamed(user, bank, "开始对账日期", dateMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "结束对账日期", dateMatch.Groups["end"].Value);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"币种：(?<currency>\S+)\s+钞汇：(?<cash>\S+)");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", currencyMatch.Groups["currency"].Value);
                SetUserNamed(user, bank, "钞汇标志", currencyMatch.Groups["cash"].Value);
                parsedUser = true;
            }
        }

        foreach (var line in lines)
        {
            if (TryParseEverbrightRecord(line, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        InferDescendingBalanceMoneyDirections(result.FlowRecords);
        return parsedUser;
    }

    private static bool ParseCgbPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines)
        {
            var text = CleanPdfValue(line.Text);
            var accountMatch = Regex.Match(text, @"账号:\s*(?<account>\S+)\s+户名:\s*(?<name>.+?)\s+起止日期:\s*(?<start>\d{4}-\d{2}-\d{2})\s+至\s+(?<end>\d{4}-\d{2}-\d{2})");
            if (!accountMatch.Success)
            {
                continue;
            }

            SetUserNamed(user, bank, "账号卡号", accountMatch.Groups["account"].Value);
            SetUserNamed(user, bank, "客户姓名", accountMatch.Groups["name"].Value);
            SetUserNamed(user, bank, "开始日期", accountMatch.Groups["start"].Value);
            SetUserNamed(user, bank, "结束日期", accountMatch.Groups["end"].Value);
            parsedUser = true;
            break;
        }

        if (TryParseCgbPositionedRecords(bank, user, document, out var positionedRecords))
        {
            result.FlowRecords.AddRange(positionedRecords);
            return parsedUser;
        }

        foreach (var group in GroupLinesByStart(lines, IsCgbRecordStart, IsCgbIgnoredLine))
        {
            if (TryParseCgbRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该广发流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParseHuaxiaPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = ApplyHuaxiaHeaderUserInfo(bank, user, document.Lines) > 0;
        var lines = document.Lines.ToList();

        var positionedRecords = ParseHuaxiaPositionedRecords(bank, user, document).ToList();
        if (positionedRecords.Count > 0)
        {
            result.FlowRecords.AddRange(positionedRecords);
        }
        else
        {
            foreach (var group in GroupLinesByStart(lines, IsHuaxiaRecordStart, IsHuaxiaIgnoredLine))
            {
                if (TryParseHuaxiaRecord(group, bank, user, out var record))
                {
                    result.FlowRecords.Add(record);
                }
                else
                {
                    AddParseWarning(result, group, "该华夏流水行未能按专用模板解析。");
                }
            }
        }

        if (result.FlowRecords.Count > 0)
        {
            var minDate = result.FlowRecords
                .Where(item => item.AccountTime.HasValue)
                .Select(item => item.AccountTime!.Value.Date)
                .DefaultIfEmpty()
                .Min();
            var maxDate = result.FlowRecords
                .Where(item => item.AccountTime.HasValue)
                .Select(item => item.AccountTime!.Value.Date)
                .DefaultIfEmpty()
                .Max();
            if (minDate != default)
            {
                if (!HasUserRawField(user, "开始日期", "起始日期"))
                {
                    SetUserNamed(user, bank, "开始日期", minDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }

                parsedUser = true;
            }

            if (maxDate != default)
            {
                if (!HasUserRawField(user, "结束日期", "终止日期", "截止日期"))
                {
                    SetUserNamed(user, bank, "结束日期", maxDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }

                parsedUser = true;
            }
        }

        return parsedUser;
    }

    private static int ApplyHuaxiaHeaderUserInfo(Bank bank, BankUser user, IEnumerable<PdfTextLine> lines)
    {
        var matched = 0;
        foreach (var line in lines)
        {
            var text = CleanPdfValue(line.Text);
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var rangeMatch = Regex.Match(text, @"查询起止日期[:：](?<start>\d{8})至(?<end>\d{8})\s+户名[:：](?<name>.+?)\s+明细范围[:：](?<scope>.+)$");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "开始日期", FormatCompactDate(rangeMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "结束日期", FormatCompactDate(rangeMatch.Groups["end"].Value));
                SetUserNamed(user, bank, "户名", rangeMatch.Groups["name"].Value);
                user["明细范围"] = CleanPdfValue(rangeMatch.Groups["scope"].Value);
                matched += 4;
                continue;
            }

            var splitRangeMatch = Regex.Match(text, @"^查询起止日期[:：](?<start>\d{8})至(?<end>\d{8})$");
            if (splitRangeMatch.Success)
            {
                SetUserNamed(user, bank, "开始日期", FormatCompactDate(splitRangeMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "结束日期", FormatCompactDate(splitRangeMatch.Groups["end"].Value));
                matched += 2;
                continue;
            }

            var splitNameMatch = Regex.Match(text, @"^户名[:：](?<name>.+)$");
            if (splitNameMatch.Success)
            {
                SetUserNamed(user, bank, "户名", splitNameMatch.Groups["name"].Value);
                matched++;
                continue;
            }

            var splitScopeMatch = Regex.Match(text, @"^明细范围[:：](?<scope>.+)$");
            if (splitScopeMatch.Success)
            {
                user["明细范围"] = CleanPdfValue(splitScopeMatch.Groups["scope"].Value);
                matched++;
                continue;
            }

            var accountMatch = Regex.Match(text, @"账号[:：](?<account>\S+)\s+卡号[:：](?<card>\S+)\s+流水编码[:：](?<code>\S+)");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "卡号", accountMatch.Groups["card"].Value);
                user["流水编码"] = CleanPdfValue(accountMatch.Groups["code"].Value);
                matched += 3;
                continue;
            }

            var splitAccountMatch = Regex.Match(text, @"^账号[:：](?<account>\S+)$");
            if (splitAccountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", splitAccountMatch.Groups["account"].Value);
                matched++;
                continue;
            }

            var splitCardMatch = Regex.Match(text, @"^卡号[:：](?<card>\S+)$");
            if (splitCardMatch.Success)
            {
                SetUserNamed(user, bank, "卡号", splitCardMatch.Groups["card"].Value);
                matched++;
                continue;
            }

            var splitCodeMatch = Regex.Match(text, @"^流水编码[:：](?<code>\S+)$");
            if (splitCodeMatch.Success)
            {
                user["流水编码"] = CleanPdfValue(splitCodeMatch.Groups["code"].Value);
                matched++;
                continue;
            }

            var typeMatch = Regex.Match(text, @"交易类型[:：](?<type>\S+)\s+币种[:：](?<currency>\S+)\s+金额区间[:：](?<range>\S+)");
            if (typeMatch.Success)
            {
                SetUserNamed(user, bank, "交易类型", typeMatch.Groups["type"].Value);
                SetUserNamed(user, bank, "币种", typeMatch.Groups["currency"].Value);
                user["金额区间"] = CleanPdfValue(typeMatch.Groups["range"].Value);
                matched += 3;
                continue;
            }

            var splitTypeMatch = Regex.Match(text, @"^交易类型[:：](?<type>\S+)$");
            if (splitTypeMatch.Success)
            {
                SetUserNamed(user, bank, "交易类型", splitTypeMatch.Groups["type"].Value);
                matched++;
                continue;
            }

            var splitCurrencyMatch = Regex.Match(text, @"^币种[:：](?<currency>\S+)$");
            if (splitCurrencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", splitCurrencyMatch.Groups["currency"].Value);
                matched++;
                continue;
            }

            var splitAmountRangeMatch = Regex.Match(text, @"^金额区间[:：](?<range>\S+)$");
            if (splitAmountRangeMatch.Success)
            {
                user["金额区间"] = CleanPdfValue(splitAmountRangeMatch.Groups["range"].Value);
                matched++;
                continue;
            }

            var totalMatch = Regex.Match(text, @"收入合计金额[:：](?<income>[+-]?\d[\d,]*\.\d{2})\s+支出合计金额[:：](?<expense>[+-]?\d[\d,]*\.\d{2})\s+交易合计笔数[:：](?<count>\d+)");
            if (totalMatch.Success)
            {
                user["收入合计金额"] = CleanPdfValue(totalMatch.Groups["income"].Value);
                user["支出合计金额"] = CleanPdfValue(totalMatch.Groups["expense"].Value);
                user["交易合计笔数"] = CleanPdfValue(totalMatch.Groups["count"].Value);
                matched += 3;
                continue;
            }

            var splitIncomeTotalMatch = Regex.Match(text, @"^收入合计金额[:：](?<income>[+-]?\d[\d,]*\.\d{2})$");
            if (splitIncomeTotalMatch.Success)
            {
                user["收入合计金额"] = CleanPdfValue(splitIncomeTotalMatch.Groups["income"].Value);
                matched++;
                continue;
            }

            var splitExpenseTotalMatch = Regex.Match(text, @"^支出合计金额[:：](?<expense>[+-]?\d[\d,]*\.\d{2})$");
            if (splitExpenseTotalMatch.Success)
            {
                user["支出合计金额"] = CleanPdfValue(splitExpenseTotalMatch.Groups["expense"].Value);
                matched++;
                continue;
            }

            var splitCountMatch = Regex.Match(text, @"^交易合计笔数[:：](?<count>\d+)$");
            if (splitCountMatch.Success)
            {
                user["交易合计笔数"] = CleanPdfValue(splitCountMatch.Groups["count"].Value);
                matched++;
                continue;
            }

            var printMatch = Regex.Match(text, @"查询时间[:：](?<time>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (printMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", printMatch.Groups["time"].Value);
                user["查询时间"] = CleanPdfValue(printMatch.Groups["time"].Value);
                matched += 2;
            }
        }

        return matched;
    }

    private static IEnumerable<FlowRecord> ParseHuaxiaPositionedRecords(Bank bank, BankUser user, PdfExtractedDocument document)
    {
        foreach (var row in BuildHuaxiaPositionedRows(document.Words))
        {
            if (TryParseHuaxiaPositionedRecord(row, bank, user, out var record))
            {
                yield return record;
            }
        }
    }

    private static IReadOnlyList<HuaxiaPositionedRow> BuildHuaxiaPositionedRows(IReadOnlyList<PdfTextWord> words)
    {
        if (words.Count == 0)
        {
            return [];
        }

        var rows = new List<HuaxiaPositionedRow>();
        foreach (var pageGroup in words.GroupBy(item => item.PageNumber).OrderBy(group => group.Key))
        {
            var pageWords = pageGroup
                .Select(item => item with { Text = CleanPdfValue(item.Text) })
                .Where(item => !string.IsNullOrWhiteSpace(item.Text))
                .OrderBy(item => item.Top)
                .ThenBy(item => item.Left)
                .ToList();
            var headerBottom = pageWords
                .Where(IsHuaxiaTableHeaderWord)
                .Select(item => item.Bottom)
                .DefaultIfEmpty(218)
                .Max() + 2;
            var footerTop = pageWords
                .Where(item => item.Top > headerBottom && IsHuaxiaTableFooterWord(item.Text))
                .Select(item => item.Top)
                .DefaultIfEmpty(double.MaxValue)
                .Min();
            var dateWords = pageWords
                .Where(item => item.Top > headerBottom
                    && item.Top < footerTop
                    && item.Left < 90
                    && Regex.IsMatch(item.Text, @"^\d{4}-\d{2}-\d{2}$"))
                .OrderBy(item => item.Top)
                .ThenBy(item => item.Left)
                .ToList();

            for (var index = 0; index < dateWords.Count; index++)
            {
                var currentDate = dateWords[index];
                var bandTop = index == 0
                    ? headerBottom
                    : (dateWords[index - 1].Top + currentDate.Top) / 2d;
                var bandBottom = index + 1 < dateWords.Count
                    ? (currentDate.Top + dateWords[index + 1].Top) / 2d
                    : footerTop;

                var rowWords = pageWords
                    .Where(item => item.Top >= bandTop && item.Top < bandBottom)
                    .OrderBy(item => item.Top)
                    .ThenBy(item => item.Left)
                    .ToList();
                var cells = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var column in HuaxiaPersonalElectronicColumns)
                {
                    var columnWords = rowWords
                        .Where(item => GetHorizontalCenter(item) >= column.Left && GetHorizontalCenter(item) < column.Right)
                        .ToList();
                    var value = JoinHuaxiaCellWords(columnWords);
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        cells[column.Key] = value;
                    }
                }

                rows.Add(new HuaxiaPositionedRow(pageGroup.Key, currentDate.Top, cells));
            }
        }

        return rows;
    }

    private static bool TryParseHuaxiaPositionedRecord(
        HuaxiaPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = GetHuaxiaCell(row, "Date");
        var amountText = GetHuaxiaCell(row, "Amount");
        var balanceText = GetHuaxiaCell(row, "Balance");
        var amount = ParseDoubleOrNull(amountText);
        if (!Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$") || !amount.HasValue)
        {
            return false;
        }

        var summary = GetHuaxiaCell(row, "Summary");
        var tradeUnit = GetHuaxiaCell(row, "TradeUnit");
        var oppositeName = GetHuaxiaCell(row, "OppositeName");
        var oppositeAccount = GetHuaxiaCell(row, "OppositeAccount");
        var oppositeBank = GetHuaxiaCell(row, "OppositeBank");
        var remark = GetHuaxiaCell(row, "Remark");

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.TradePlace = tradeUnit;
        record.NetNum = tradeUnit;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.OppositeBank = oppositeBank;
        record.Remark = remark;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "卡号", record.Account);
        SetFlowRaw(record, "记账日期", date);
        SetFlowRaw(record, "交易日期", date);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "交易机构", tradeUnit);
        SetFlowRaw(record, "商户网点号及名", tradeUnit);
        SetFlowRaw(record, "对方姓名", oppositeName);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方卡/账号", oppositeAccount);
        SetFlowRaw(record, "对方卡号账号", oppositeAccount);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "对方开户行", oppositeBank);
        SetFlowRaw(record, "对方银行", oppositeBank);
        SetFlowRaw(record, "附言", remark);
        return true;
    }

    private static string GetHuaxiaCell(HuaxiaPositionedRow row, string key)
    {
        return row.Cells.TryGetValue(key, out var value) ? value : string.Empty;
    }

    private static double GetHorizontalCenter(PdfTextWord word)
    {
        return (word.Left + word.Right) / 2d;
    }

    private static bool IsHuaxiaTableHeaderWord(PdfTextWord word)
    {
        return word.Text is "记账日期" or "摘要" or "交易金额" or "余额" or "交易机构" or "对方姓名" or "对方卡/账号" or "对方开户行" or "附言"
            or "Accounting" or "Description" or "Transaction" or "Amount" or "Balance" or "Unit" or "Counterparty" or "Card/Account" or "No." or "Bank" or "Remarks";
    }

    private static bool IsHuaxiaTableFooterWord(string text)
    {
        return text.StartsWith("查询时间", StringComparison.Ordinal)
            || text.StartsWith("Query", StringComparison.Ordinal)
            || text.StartsWith("1.", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^总\d+页$")
            || Regex.IsMatch(text, @"^第\d+页$");
    }

    private static string JoinHuaxiaCellWords(IEnumerable<PdfTextWord> words)
    {
        return CleanPdfValue(string.Concat(words
            .OrderBy(item => item.Top)
            .ThenBy(item => item.Left)
            .Select(item => item.Text)));
    }

    private static string FormatCompactDate(string value)
    {
        var text = CleanPdfValue(value);
        return DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : text;
    }

    private static bool HasUserRawField(BankUser user, params string[] fieldNames)
    {
        return fieldNames.Any(fieldName =>
            user.ExtraFields.TryGetValue(fieldName, out var value) && !string.IsNullOrWhiteSpace(value));
    }

    private static bool ParseWechatPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(120))
        {
            var text = CleanPdfValue(line.Text);
            var codeMatch = Regex.Match(text, @"编号\s*[：:]\s*(?<code>[A-Za-z0-9_-]+)");
            if (codeMatch.Success)
            {
                SetUserNamed(user, bank, "编号", codeMatch.Groups["code"].Value);
            }

            var currencyMatch = Regex.Match(text, @"币种\s*[：:]\s*(?<currency>[^/]+)");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", currencyMatch.Groups["currency"].Value);
            }

            var rangeMatch = Regex.Match(text, @"交易明细对应时间段\s*(?<start>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})至(?<end>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", rangeMatch.Groups["end"].Value);
            }
        }

        // The identity sentence in WeChat PDFs is frequently split into several PDF text
        // lines. Parse the first-page header as one normalized string so a table row can
        // never be mistaken for user information.
        var parsedUser = TryApplyWechatUserHeader(bank, user, lines);
        TryApplyWechatStatementRange(bank, user, lines);
        if (!parsedUser)
        {
            AddWechatUserHeaderWarning(result, lines);
        }

        var directionRules = WechatPdfDirectionRuleCatalog.Load();
        if (!string.IsNullOrWhiteSpace(directionRules.ErrorMessage))
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Warning,
                Message = directionRules.ErrorMessage
            });
        }

        var positionedRows = BuildWechatPositionedRows(document.Words);
        var positionedRecords = new List<FlowRecord>(positionedRows.Count);
        var failedPositionedRows = new List<PdfPositionedRow>();
        foreach (var row in positionedRows)
        {
            if (TryParseWechatPositionedRecord(row, bank, user, directionRules, out var record))
            {
                positionedRecords.Add(record);
            }
            else
            {
                failedPositionedRows.Add(row);
            }
        }

        if (positionedRecords.Count > 0)
        {
            result.FlowRecords.AddRange(positionedRecords);
            AddWechatPositionedRowWarning(result, failedPositionedRows);
        }
        else
        {
            foreach (var group in GroupWechatRecords(lines))
            {
                if (TryParseWechatRecord(group, bank, user, directionRules, out var record))
                {
                    result.FlowRecords.Add(record);
                }
                else if (GroupContainsMoney(group))
                {
                    AddParseWarning(result, group, "该微信流水行未能按专用模板解析。");
                }
            }
        }

        return parsedUser;
    }

    private static bool IsSpdbPersonalHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易日期" or "交易时间" or "交易账号" or "交易名称"
            or "交易金额" or "账户余额" or "对手姓名" or "对手账号" or "交易摘要"
            or "Date" or "Time" or "Account" or "Name" or "Amount" or "Balance"
            or "Counter" or "Opponent" or "Summary";
    }

    private static bool IsSpdbPersonalFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return Regex.IsMatch(value, @"^第\s*\d+\s*页")
            || value.StartsWith("Page", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseSpdbPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = GetPositionedCell(row, "Date");
        var time = GetPositionedCell(row, "Time");
        var account = GetPositionedCell(row, "Account");
        var transactionName = GetPositionedCell(row, "TransactionName");
        var amountText = GetPositionedCell(row, "Amount");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(date, @"^\d{8}$")
            || !Regex.IsMatch(time, @"^\d{6}$")
            || string.IsNullOrWhiteSpace(transactionName)
            || ParseDoubleOrNull(amountText) is not double amount)
        {
            return false;
        }

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = account;
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.ProductBrief = transactionName;
        record.ProductName = transactionName;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.OppositeUsername = GetPositionedCell(row, "OppositeName");
        record.OppositeAccount = GetPositionedCell(row, "OppositeAccount");
        record.Remark = GetPositionedCell(row, "Summary");
        record.TradeExplain = record.Remark;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "交易账户", record.Account);
        SetFlowRaw(record, "交易账号", record.Account);
        SetFlowRaw(record, "交易时间", $"{date} {time}");
        SetFlowRaw(record, "入账日期", date);
        SetFlowRaw(record, "交易摘要", record.ProductBrief);
        SetFlowRaw(record, "交易名称", record.ProductBrief);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "帐户余额", balanceText);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对手姓名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对手账号", record.OppositeAccount);
        SetFlowRaw(record, "备注", record.Remark);
        SetFlowRaw(record, "交易说明", record.TradeExplain);
        return true;
    }

    private static bool TryApplyWechatStatementRange(
        Bank bank,
        BankUser user,
        IReadOnlyList<PdfTextLine> lines)
    {
        if (lines.Count == 0)
        {
            return false;
        }

        var firstPage = lines.Min(item => item.PageNumber);
        var headerText = CleanPdfValue(string.Join(' ', lines
            .Where(item => item.PageNumber == firstPage)
            .Take(180)
            .Select(item => item.Text)));
        var match = Regex.Match(
            headerText,
            @"\u4EA4\u6613\u660E\u7EC6\u5BF9\u5E94\u65F6\u95F4\u6BB5\s*(?<start>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})\s*\u81F3\s*(?<end>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
        if (!match.Success)
        {
            return false;
        }

        SetUserNamed(user, bank, "\u8D77\u59CB\u65E5\u671F", match.Groups["start"].Value);
        SetUserNamed(user, bank, "\u7EC8\u6B62\u65E5\u671F", match.Groups["end"].Value);
        return true;
    }

    private static bool TryApplyWechatUserHeader(
        Bank bank,
        BankUser user,
        IReadOnlyList<PdfTextLine> lines)
    {
        if (lines.Count == 0)
        {
            return false;
        }

        var firstPage = lines.Min(item => item.PageNumber);
        var headerText = string.Concat(lines
            .Where(item => item.PageNumber == firstPage)
            .Take(160)
            .Select(item => item.Text));
        var identityMatch = Regex.Match(
            NormalizeWechatHeaderText(headerText),
            @"兹证明[：:](?<name>.+?)[（(]居民身份证[：:](?<id>[^）)]+)[）)][，,]?在其微信号[：:](?<account>.+?)中的交易明细");
        if (!identityMatch.Success)
        {
            return false;
        }

        var name = CleanPdfValue(identityMatch.Groups["name"].Value);
        var idNumber = CleanPdfValue(identityMatch.Groups["id"].Value).ToUpperInvariant();
        var wechatAccount = CleanPdfValue(identityMatch.Groups["account"].Value);
        if (!IsWechatUserHeaderValid(name, idNumber, wechatAccount))
        {
            return false;
        }

        SetUserNamed(user, bank, "姓名", name);
        SetUserNamed(user, bank, "身份证", idNumber);
        SetUserNamed(user, bank, "微信号", wechatAccount);
        return true;
    }

    private static string NormalizeWechatHeaderText(string value)
    {
        return string.Concat(CleanPdfValue(value).Where(character => !char.IsWhiteSpace(character)));
    }

    private static bool IsWechatUserHeaderValid(string name, string idNumber, string wechatAccount)
    {
        return Regex.IsMatch(name, @"^[^\d（）()，,：:\s]{1,60}$")
            && Regex.IsMatch(idNumber, @"^(?:\d{15}|\d{17}[\dX])$")
            && Regex.IsMatch(wechatAccount, @"^[A-Za-z][A-Za-z0-9_-]{5,}$");
    }

    private static void AddWechatUserHeaderWarning(PdfImportResult result, IReadOnlyList<PdfTextLine> lines)
    {
        if (result.Issues.Any(item => item.Message.Contains("姓名、身份证号和微信号", StringComparison.Ordinal)))
        {
            return;
        }

        var line = lines.FirstOrDefault(item => item.Text.Contains("兹证明", StringComparison.Ordinal));
        result.Issues.Add(new PdfImportIssue
        {
            Severity = PdfImportIssueSeverity.Warning,
            PageNumber = line?.PageNumber,
            LineNumber = line?.LineNumber,
            Message = "未能同时识别微信 PDF 的姓名、身份证号和微信号，已跳过用户信息导入。",
            RawText = line?.Text ?? string.Empty
        });
    }

    private static bool ParseAlipayPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        // Alipay statements reuse each text line in grouping and field extraction. Normalize it once
        // here instead of allocating and applying the same cleanup again for every parsed record.
        var lines = document.Lines
            .Select(line => new PdfTextLine(line.PageNumber, line.LineNumber, CleanPdfValue(line.Text)))
            .ToList();
        foreach (var line in lines.Take(120))
        {
            var text = line.Text;
            var codeMatch = Regex.Match(text, @"编号:\s*(?<code>\S+)");
            if (codeMatch.Success)
            {
                SetUserNamed(user, bank, "编号", codeMatch.Groups["code"].Value);
                parsedUser = true;
            }

            var identityMatch = Regex.Match(text, @"兹证明:(?<name>.+?)\(证件号码:(?<id>[^)]+)\)在其支付宝账号(?<account>\S+)中");
            if (identityMatch.Success)
            {
                SetUserNamed(user, bank, "姓名", identityMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "身份证", identityMatch.Groups["id"].Value);
                SetUserNamed(user, bank, "支付宝账户", identityMatch.Groups["account"].Value);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"币种：(?<currency>[^/]+)");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", currencyMatch.Groups["currency"].Value);
                parsedUser = true;
            }

            var rangeMatch = Regex.Match(text, @"交易时间段：(?<start>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})\s+至\s+(?<end>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", rangeMatch.Groups["end"].Value);
                parsedUser = true;
            }

            var typeMatch = Regex.Match(text, @"交易类型：(?<type>.+)$");
            if (typeMatch.Success)
            {
                SetUserNamed(user, bank, "交易类型", typeMatch.Groups["type"].Value);
                parsedUser = true;
            }
        }

        var parsedRecords = new List<FlowRecord>();
        var groups = GroupAlipayRecords(lines).ToList();
        var parseWarningStart = result.Issues.Count;
        foreach (var group in groups)
        {
            if (TryParseAlipayRecord(group, bank, user, out var record))
            {
                parsedRecords.Add(record);
            }
            else
            {
                AddParseWarning(result, group, "该支付宝流水行未能按专用模板解析。");
            }
        }

        var positionedRecords = ParseAlipayPositionedRecords(bank, user, document).ToList();
        parsedRecords.AddRange(ApplyAlipayPositionedOrderFields(parsedRecords, positionedRecords));
        if (positionedRecords.Count >= groups.Count && result.Issues.Count > parseWarningStart)
        {
            result.Issues.RemoveRange(parseWarningStart, result.Issues.Count - parseWarningStart);
        }

        parsedRecords = parsedRecords
            .OrderBy(record => record.AccountTime ?? DateTime.MaxValue)
            .ToList();
        result.FlowRecords.AddRange(parsedRecords);
        return parsedUser;
    }

    private static IEnumerable<FlowRecord> ParseAlipayPositionedRecords(
        Bank bank,
        BankUser user,
        PdfExtractedDocument document)
    {
        foreach (var row in BuildAlipayPositionedRows(document.Words))
        {
            if (TryParseAlipayPositionedRecord(row, bank, user, out var record))
            {
                yield return record;
            }
        }
    }

    private static IReadOnlyList<FlowRecord> ApplyAlipayPositionedOrderFields(
        IReadOnlyList<FlowRecord> parsedRecords,
        IEnumerable<FlowRecord> positionedRecords)
    {
        var positionedByKey = new Dictionary<(long TimeTicks, double? Amount), Queue<FlowRecord>>();
        foreach (var positionedRecord in positionedRecords.Where(record => record.AccountTime.HasValue))
        {
            var key = (positionedRecord.AccountTime!.Value.Ticks, positionedRecord.TradeMoney);
            if (!positionedByKey.TryGetValue(key, out var queue))
            {
                queue = new Queue<FlowRecord>();
                positionedByKey[key] = queue;
            }

            queue.Enqueue(positionedRecord);
        }

        foreach (var parsedRecord in parsedRecords.Where(record => record.AccountTime.HasValue))
        {
            var key = (parsedRecord.AccountTime!.Value.Ticks, parsedRecord.TradeMoney);
            if (!positionedByKey.TryGetValue(key, out var queue) || queue.Count == 0)
            {
                continue;
            }

            var positionedRecord = queue.Dequeue();
            // Wrapped Alipay cells cannot be separated reliably by flattened text. Once
            // timestamp and signed amount match, the fixed table columns are authoritative.
            parsedRecord.OppositeUsername = positionedRecord.OppositeUsername;
            parsedRecord.ProductBrief = positionedRecord.ProductBrief;
            parsedRecord.ProductName = positionedRecord.ProductName;
            parsedRecord.TradeChannel = positionedRecord.TradeChannel;
            parsedRecord.CashCheck = positionedRecord.CashCheck;
            parsedRecord.IncomeAttribute = positionedRecord.IncomeAttribute;
            parsedRecord.IncomeFlag = positionedRecord.IncomeFlag;
            parsedRecord.Usage = positionedRecord.Usage;
            parsedRecord.CreditAmount = positionedRecord.CreditAmount;
            parsedRecord.DebitAmount = positionedRecord.DebitAmount;

            foreach (var (fieldName, value) in positionedRecord.ExtraFields)
            {
                parsedRecord[fieldName] = value;
            }

            if (!string.IsNullOrWhiteSpace(positionedRecord.SerialNum))
            {
                parsedRecord.SerialNum = positionedRecord.SerialNum;
                SetFlowRaw(parsedRecord, "交易订单号", parsedRecord.SerialNum);
                SetFlowRaw(parsedRecord, "流水号", parsedRecord.SerialNum);
            }

            if (!string.IsNullOrWhiteSpace(positionedRecord.MerchantName))
            {
                parsedRecord.MerchantName = positionedRecord.MerchantName;
                SetFlowRaw(parsedRecord, "商家订单号", parsedRecord.MerchantName);
            }
        }

        return positionedByKey.Values.SelectMany(queue => queue).ToList();
    }

    private static IReadOnlyList<PdfPositionedRow> BuildAlipayPositionedRows(IReadOnlyList<PdfTextWord> words)
    {
        var columns = new[]
        {
            new PdfPositionedColumnSpec("Direction", 40d, 72d),
            new PdfPositionedColumnSpec("Counterparty", 72d, 130d),
            new PdfPositionedColumnSpec("Product", 130d, 206d),
            new PdfPositionedColumnSpec("Payment", 206d, 254d),
            new PdfPositionedColumnSpec("Amount", 254d, 294d),
            new PdfPositionedColumnSpec("TradeOrder", 294d, 394d),
            new PdfPositionedColumnSpec("MerchantOrder", 394d, 490d),
            new PdfPositionedColumnSpec("TradeTime", 490d, 560d)
        };

        return BuildPositionedRowsWithTopLead(
            words,
            columns,
            IsAlipayPositionedHeaderWord,
            IsAlipayPositionedFooterWord,
            @"^(?:收入|支出|不计)$",
            72d,
            0d,
            3d);
    }

    private static bool TryParseAlipayPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var direction = NormalizeAlipayPositionedDirection(GetPositionedCell(row, "Direction"));
        var amountText = GetPositionedCell(row, "Amount");
        var accountTime = ParseAlipayPositionedDateTime(GetPositionedCell(row, "TradeTime"));
        var amount = ParseDoubleOrNull(amountText);
        if (string.IsNullOrWhiteSpace(direction) || !accountTime.HasValue || !amount.HasValue)
        {
            return false;
        }

        var signedAmount = ApplyPaymentDirection(amount, direction);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = accountTime;
        record.SerialNum = GetPositionedCell(row, "TradeOrder");
        record.ProductBrief = GetPositionedCell(row, "Product");
        record.ProductName = record.ProductBrief;
        record.TradeChannel = GetPositionedCell(row, "Payment");
        record.CashCheck = record.TradeChannel;
        record.OppositeUsername = GetPositionedCell(row, "Counterparty");
        record.MerchantName = GetPositionedCell(row, "MerchantOrder");
        record.TradeMoney = signedAmount;
        record.IncomeAttribute = direction;
        record.IncomeFlag = direction;
        record.Usage = direction;
        ApplySignedAmountColumns(record, signedAmount);

        if (direction == "不计收支")
        {
            record.CreditAmount = null;
            record.DebitAmount = null;
        }

        SetFlowRaw(record, "交易订单号", record.SerialNum);
        SetFlowRaw(record, "流水号", record.SerialNum);
        SetFlowRaw(record, "交易时间", accountTime.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        SetFlowRaw(record, "收支", direction);
        SetFlowRaw(record, "金额", amountText);
        SetFlowRaw(record, "资金渠道", record.TradeChannel);
        SetFlowRaw(record, "收/付款方式", record.TradeChannel);
        SetFlowRaw(record, "交易对方", record.OppositeUsername);
        SetFlowRaw(record, "商品说明", record.ProductBrief);
        SetFlowRaw(record, "商家订单号", record.MerchantName);
        return true;
    }

    private static bool IsAlipayPositionedHeaderWord(PdfTextWord word)
    {
        return word.Text is "收/支" or "交易对方" or "商品说明" or "收/付款方式" or "金额"
            or "交易订单号" or "商家订单号" or "交易时间";
    }

    private static bool IsAlipayPositionedFooterWord(string text)
    {
        return text.Contains("支付宝支付科技有限公司", StringComparison.Ordinal)
            || text == "第"
            || text == "页/共"
            || Regex.IsMatch(text, @"^第\s*\d+\s*页(?:\s*/\s*共\s*\d+\s*页)?$");
    }

    private static string NormalizeAlipayPositionedDirection(string value)
    {
        var text = CleanPdfValue(value);
        if (text.Contains("不计", StringComparison.Ordinal))
        {
            return "不计收支";
        }

        return text.Contains("收入", StringComparison.Ordinal)
            ? "收入"
            : text.Contains("支出", StringComparison.Ordinal)
                ? "支出"
                : string.Empty;
    }

    private static DateTime? ParseAlipayPositionedDateTime(string value)
    {
        var match = Regex.Match(CleanPdfValue(value), @"(?<date>\d{4}-\d{2}-\d{2})(?<time>\d{2}:\d{2}:\d{2})");
        return match.Success
            ? ParseDateTimeOrNull($"{match.Groups["date"].Value} {match.Groups["time"].Value}")
            : null;
    }

    private static bool ParseSpdbCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(180))
        {
            var text = CleanPdfValue(line.Text);
            var customerMatch = Regex.Match(text, @"客户名称\s+Customer\s+Name\s+(?<name>.+)$");
            if (customerMatch.Success)
            {
                SetUserNamed(user, bank, "客户户名", customerMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var accountNameMatch = Regex.Match(text, @"^(?<name>.+?)账户名称\s+Account\s+Name$");
            if (accountNameMatch.Success)
            {
                SetUserNamed(user, bank, "客户户名", accountNameMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var customerNumberMatch = Regex.Match(
                text,
                @"客户(?:号|编号)\s+Customer\s+Number\s*[:：]?\s*(?<customer>[A-Za-z0-9]+)");
            if (customerNumberMatch.Success)
            {
                var customerNumber = CleanPdfValue(customerNumberMatch.Groups["customer"].Value);
                SetUserNamed(user, bank, "客户编号", customerNumber);
                user["客户号"] = customerNumber;
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"账号\s+Account\s+Number\s+(?<account>\d+)");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                parsedUser = true;
            }

            var rangeMatch = Regex.Match(text, @"账单统计日期\s+Start\s+Time\s+&\s+End\s+Time\s+(?<start>\d{4}/\d{2}/\d{2})\s+-\s+(?<end>\d{4}/\d{2}/\d{2})\s+开户行\s+The\s+Bank\s+of\s+Account\s+Opening\s+(?<branch>.+?)(?:\s+Page\s+\d+\s+of\s+\d+)?$");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", rangeMatch.Groups["end"].Value);
                SetUserNamed(user, bank, "开户行", rangeMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "年份", rangeMatch.Groups["start"].Value[..4]);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"账单币种\s+Currency\s+(?<currency>.+?)(?:\s+CNY)?$");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(currencyMatch.Groups["currency"].Value));
                parsedUser = true;
            }

            var openingBalanceMatch = Regex.Match(text, @"期初余额\s+Opening\s+Balance\s+(?<balance>[+-]?\d[\d,]*\.\d{2})");
            if (openingBalanceMatch.Success && decimal.TryParse(openingBalanceMatch.Groups["balance"].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var openingBalance))
            {
                user.OpeningBalance = openingBalance;
                parsedUser = true;
            }
        }

        var positionedRecords = new List<FlowRecord>();
        foreach (var row in BuildPositionedRows(
            document.Words,
            SpdbCorporateColumns,
            IsSpdbCorporateHeaderWord,
            IsSpdbCorporateFooterWord,
            @"^\d{4}/\d{2}/\d{2}$",
            90,
            250))
        {
            if (TryParseSpdbCorporateRecord(row, bank, user, out var record))
            {
                positionedRecords.Add(record);
            }
        }

        var textRecords = new List<FlowRecord>();
        double? previousSpdbBalance = user.OpeningBalance != 0 ? (double)user.OpeningBalance : null;
        foreach (var group in GroupLinesByStart(lines, IsSpdbCorporateTextRecordStart, IsSpdbCorporateTextIgnoredLine))
        {
            if (TryParseSpdbCorporateTextRecord(group, bank, user, previousSpdbBalance, out var record))
            {
                textRecords.Add(record);
                previousSpdbBalance = record.Balance ?? previousSpdbBalance;
            }
        }

        List<FlowRecord> importedRecords;
        if (textRecords.Count > positionedRecords.Count)
        {
            MergeSpdbCorporatePositionedRecords(textRecords, positionedRecords);
            importedRecords = textRecords;
        }
        else
        {
            importedRecords = positionedRecords;
        }

        foreach (var record in importedRecords)
        {
            StripSpdbCorporatePositionedArtifacts(record);
            NormalizeSpdbCorporateRefundRecord(record);
        }

        result.FlowRecords.AddRange(importedRecords);
        InferSpdbCorporateMoneyDirections(importedRecords);
        return parsedUser;
    }

    private static bool ParseCibCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(120))
        {
            var text = CleanPdfValue(line.Text);
            var rangeMatch = Regex.Match(text, @"打印日期:\s*(?<print>\d{4}-\d{2}-\d{2})\s+本期时间范围:\s*(?<start>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})\s+至\s+(?<end>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "打印时间", rangeMatch.Groups["print"].Value);
                SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", rangeMatch.Groups["end"].Value);
                SetUserNamed(user, bank, "年份", rangeMatch.Groups["start"].Value[..4]);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"活期账号:\s*(?<account>\d+)\s+币种:\s*(?<currency>\S+)");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(accountMatch.Groups["currency"].Value));
                parsedUser = true;
            }

            var nameMatch = Regex.Match(text, @"户名:\s*(?<name>.+?)\s+开户行:\s*(?<branch>.+)$");
            if (nameMatch.Success)
            {
                SetUserNamed(user, bank, "户名", nameMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "开户行", nameMatch.Groups["branch"].Value);
                parsedUser = true;
            }
        }

        foreach (var group in GroupLinesByStart(lines, IsCibCorporateTextRecordStart, IsCibCorporateTextIgnoredLine))
        {
            if (TryParseCibCorporateTextRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else if (GroupContainsMoney(group))
            {
                AddParseWarning(result, group, "该兴业对公流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParseCmbPersonalPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        foreach (var line in document.Lines.Where(item => item.PageNumber == 1).Take(50))
        {
            var text = CleanPdfValue(line.Text);
            var periodMatch = Regex.Match(text, @"^(?<start>\d{4}-\d{2}-\d{2})\s*--\s*(?<end>\d{4}-\d{2}-\d{2})$");
            if (periodMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", periodMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", periodMatch.Groups["end"].Value);
                parsedUser = true;
                continue;
            }

            var nameMatch = Regex.Match(text, @"^户\s*名[:：]\s*(?<name>.+)$");
            if (nameMatch.Success)
            {
                SetUserNamed(user, bank, "户口名称", nameMatch.Groups["name"].Value);
                parsedUser = true;
                continue;
            }

            var accountMatch = Regex.Match(text, @"^账号[:：]\s*(?<account>\d+)$");
            if (accountMatch.Success)
            {
                var account = accountMatch.Groups["account"].Value;
                SetUserNamed(user, bank, "户口号", account);
                SetUserNamed(user, bank, "账号序号", account);
                parsedUser = true;
                continue;
            }

            var accountTypeMatch = Regex.Match(text, @"^账户类型[:：]\s*(?<type>.+)$");
            if (accountTypeMatch.Success)
            {
                SetUserNamed(user, bank, "账号类型", accountTypeMatch.Groups["type"].Value);
                parsedUser = true;
                continue;
            }

            var branchMatch = Regex.Match(text, @"^开\s*户\s*行[:：]\s*(?<branch>.+)$");
            if (branchMatch.Success)
            {
                var branch = branchMatch.Groups["branch"].Value;
                SetUserNamed(user, bank, "开户行", branch);
                SetUserNamed(user, bank, "网点名称", branch);
                parsedUser = true;
                continue;
            }

            var printTimeMatch = Regex.Match(text, @"^申请时间[:：]\s*(?<time>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})$");
            if (printTimeMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", printTimeMatch.Groups["time"].Value);
                parsedUser = true;
                continue;
            }

            var verificationMatch = Regex.Match(text, @"^验\s*证\s*码[:：]\s*(?<code>[A-Za-z0-9]+)$");
            if (verificationMatch.Success)
            {
                SetUserNamed(user, bank, "验证码", verificationMatch.Groups["code"].Value);
                parsedUser = true;
            }
        }

        foreach (var row in BuildCmbPersonalPositionedRows(document.Words))
        {
            if (TryParseCmbPersonalPositionedRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        ApplyCmbPersonalOpeningBalances(user, bank, result.FlowRecords);
        return parsedUser;
    }

    private static bool ParseBocomPersonalPdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = ApplyBocomPersonalHeaderUserInfo(bank, user, document);

        foreach (var row in BuildPositionedRows(
            document.Words,
            BocomPersonalColumns,
            IsBocomPersonalHeaderWord,
            IsBocomPersonalFooterWord,
            @"^\d{4}-\d{2}-\d{2}$",
            110,
            0))
        {
            if (TryParseBocomPersonalPositionedRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        if (user.OpeningBalance == 0 && result.FlowRecords.FirstOrDefault() is { Balance: { } firstBalance } firstRecord)
        {
            var openingBalance = firstBalance - (firstRecord.TradeMoney ?? 0);
            user.OpeningBalance = (decimal)openingBalance;
            SetUserNamed(user, bank, "期初余额", openingBalance.ToString("0.00", CultureInfo.InvariantCulture));
        }

        return parsedUser;
    }

    private static bool ApplyBocomPersonalHeaderUserInfo(Bank bank, BankUser user, PdfExtractedDocument document)
    {
        var headerCandidates = new[]
        {
            string.Concat(document.Lines.Where(line => line.PageNumber == 1).Take(100).Select(line => line.Text)),
            string.Concat(document.Words.Where(word => word.PageNumber == 1)
                .OrderBy(word => word.Top)
                .ThenBy(word => word.Left)
                .Select(word => word.Text))
        };
        var matched = false;

        foreach (var header in headerCandidates.Where(text => !string.IsNullOrWhiteSpace(text)))
        {
            var accountMatch = Regex.Match(header, @"账号\s*/\s*卡号\s*[：:]?\s*(?<account>\d{10,})");
            if (accountMatch.Success)
            {
                var account = accountMatch.Groups["account"].Value;
                user.AccountNo = account;
                user.CardNo = account;
                SetUserNamed(user, bank, "账号卡号", account);
                matched = true;
            }

            var nameMatch = Regex.Match(header, @"户名\s*[：:]?\s*(?<name>.+?)(?=查询起日|查询止日|打印时间|柜员号|币种|证件|交易日期)", RegexOptions.Singleline);
            if (nameMatch.Success)
            {
                var name = CleanPdfValue(nameMatch.Groups["name"].Value);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    user.AccountName = name;
                    SetUserNamed(user, bank, "户名", name);
                    matched = true;
                }
            }

            var startMatch = Regex.Match(header, @"查询起日\s*[：:]?\s*(?<date>\d{4}-\d{2}-\d{2})");
            if (startMatch.Success)
            {
                var date = startMatch.Groups["date"].Value;
                user.StartDate = ParseDateTimeOrNull(date) ?? user.StartDate;
                SetUserNamed(user, bank, "查询起日", date);
                matched = true;
            }

            var endMatch = Regex.Match(header, @"查询止日\s*[：:]?\s*(?<date>\d{4}-\d{2}-\d{2})");
            if (endMatch.Success)
            {
                var date = endMatch.Groups["date"].Value;
                user.EndDate = ParseDateTimeOrNull(date) ?? user.EndDate;
                SetUserNamed(user, bank, "查询止日", date);
                matched = true;
            }

            var printMatch = Regex.Match(header, @"打印时间\s*[：:]?\s*(?<time>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (printMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", printMatch.Groups["time"].Value);
                SetUserNamed(user, bank, "查询时间", printMatch.Groups["time"].Value);
                matched = true;
            }

            var tellerMatch = Regex.Match(header, @"柜员号\s*[：:]?\s*(?<teller>[A-Za-z0-9]+)");
            if (tellerMatch.Success)
            {
                SetUserNamed(user, bank, "查询柜员", tellerMatch.Groups["teller"].Value);
                matched = true;
            }

            var currencyMatch = Regex.Match(header, @"币种\s*[：:]?\s*(?<currency>人民币|RMB|CNY)");
            if (currencyMatch.Success)
            {
                var currency = NormalizeCurrencyText(currencyMatch.Groups["currency"].Value);
                user.Currency = currency;
                SetUserNamed(user, bank, "币种", currency);
                matched = true;
            }
        }

        // PdfPig's content-order text puts the BOCOM header values before the labels
        // on some documents (the two-column header is emitted out of visual order).
        // Read the actual label/value pairs by their fixed horizontal relationship and
        // apply them last so those values always win over the text-order fallback.
        var positionedAccount = GetBocomPersonalHeaderValue(document, "账号/卡号");
        if (Regex.IsMatch(positionedAccount, @"^\d{10,}$"))
        {
            user.AccountNo = positionedAccount;
            user.CardNo = positionedAccount;
            SetUserNamed(user, bank, "账号卡号", positionedAccount);
            matched = true;
        }

        var positionedName = GetBocomPersonalHeaderValue(document, "户名");
        if (!string.IsNullOrWhiteSpace(positionedName))
        {
            user.AccountName = positionedName;
            SetUserNamed(user, bank, "户名", positionedName);
            matched = true;
        }

        var positionedStart = GetBocomPersonalHeaderValue(document, "查询起日");
        if (Regex.IsMatch(positionedStart, @"^\d{4}-\d{2}-\d{2}$"))
        {
            user.StartDate = ParseDateTimeOrNull(positionedStart) ?? user.StartDate;
            SetUserNamed(user, bank, "查询起日", positionedStart);
            matched = true;
        }

        var positionedEnd = GetBocomPersonalHeaderValue(document, "查询止日");
        if (Regex.IsMatch(positionedEnd, @"^\d{4}-\d{2}-\d{2}$"))
        {
            user.EndDate = ParseDateTimeOrNull(positionedEnd) ?? user.EndDate;
            SetUserNamed(user, bank, "查询止日", positionedEnd);
            matched = true;
        }

        var positionedPrintTime = GetBocomPersonalPrintTime(document);
        if (DateTime.TryParseExact(
                positionedPrintTime,
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            SetUserNamed(user, bank, "打印日期", positionedPrintTime);
            SetUserNamed(user, bank, "查询时间", positionedPrintTime);
            matched = true;
        }

        var positionedTeller = GetBocomPersonalHeaderValue(document, "柜员号");
        if (!string.IsNullOrWhiteSpace(positionedTeller))
        {
            SetUserNamed(user, bank, "查询柜员", positionedTeller);
            matched = true;
        }

        var positionedCurrency = GetBocomPersonalHeaderValue(document, "币种");
        if (!string.IsNullOrWhiteSpace(positionedCurrency))
        {
            var currency = positionedCurrency.StartsWith("人民币", StringComparison.Ordinal) ? "人民币" : NormalizeCurrencyText(positionedCurrency);
            user.Currency = currency;
            SetUserNamed(user, bank, "币种", currency);
            matched = true;
        }

        return matched;
    }

    private static string GetBocomPersonalHeaderValue(PdfExtractedDocument document, string label)
    {
        var labelWord = document.Words
            .Where(word => word.PageNumber == 1)
            .OrderBy(word => word.Top)
            .ThenBy(word => word.Left)
            .FirstOrDefault(word => CleanPdfValue(word.Text).TrimEnd(':', '：').StartsWith(label, StringComparison.Ordinal));
        if (labelWord is null)
        {
            return string.Empty;
        }

        // Values are printed 4–6 points below each Chinese label. The following
        // English label starts roughly ten points below, so a nine-point band keeps
        // the value separate without relying on PDF content order.
        return CleanPdfValue(string.Concat(document.Words
            .Where(word => word.PageNumber == 1
                && word.Left >= labelWord.Right + 8d
                && word.Left < labelWord.Right + 200d
                && word.Top >= labelWord.Top - 1d
                && word.Top <= labelWord.Top + 9d)
            .OrderBy(word => word.Top)
            .ThenBy(word => word.Left)
            .Select(word => word.Text)));
    }

    private static string GetBocomPersonalPrintTime(PdfExtractedDocument document)
    {
        var labelWord = document.Words
            .Where(word => word.PageNumber == 1)
            .OrderBy(word => word.Top)
            .ThenBy(word => word.Left)
            .FirstOrDefault(word => CleanPdfValue(word.Text).TrimEnd(':', '：').StartsWith("打印时间", StringComparison.Ordinal));
        if (labelWord is null)
        {
            return string.Empty;
        }

        // 日期与时间的基线会有不到一像素的偏差，按 Top 排序会让时间排在日期前。
        // 因此分别取值区域内的日期、时间 token 后再组合，稳定桥接到“查询时间”。
        var values = document.Words
            .Where(word => word.PageNumber == 1
                && word.Left >= labelWord.Right + 8d
                && word.Left < labelWord.Right + 200d
                && word.Top >= labelWord.Top - 1d
                && word.Top <= labelWord.Top + 9d)
            .Select(word => CleanPdfValue(word.Text))
            .ToArray();
        var date = values.FirstOrDefault(value => Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}$"));
        var time = values.FirstOrDefault(value => Regex.IsMatch(value, @"^\d{2}:\d{2}:\d{2}$"));
        return string.IsNullOrWhiteSpace(date) || string.IsNullOrWhiteSpace(time)
            ? string.Empty
            : $"{date} {time}";
    }

    private static bool TryParseBocomPersonalPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var dateText = GetPositionedCell(row, "Date");
        var tradePlace = GetPositionedCell(row, "TradePlace");
        var tradeType = GetPositionedCell(row, "TradeType");
        var direction = CleanPdfValue(GetPositionedCell(row, "Direction")).ToUpperInvariant();
        var amountText = GetPositionedCell(row, "Amount").Replace('−', '-');
        var balanceText = GetPositionedCell(row, "Balance").Replace('−', '-');
        if (!Regex.IsMatch(dateText, @"^\d{4}-\d{2}-\d{2}$")
            || direction is not ("D" or "C" or "借" or "贷")
            || !IsPdfMoneyToken(amountText)
            || !IsPdfMoneyToken(balanceText))
        {
            return false;
        }

        var amount = ParseDoubleOrNull(amountText);
        var balance = ParseDoubleOrNull(balanceText);
        if (!amount.HasValue || !balance.HasValue)
        {
            return false;
        }

        var signedAmount = direction is "D" or "借"
            ? -Math.Abs(amount.Value)
            : Math.Abs(amount.Value);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(dateText);
        record.TradePlace = tradePlace;
        record.ProductName = tradeType;
        record.ProductType = tradeType;
        record.ProductBrief = tradeType;
        record.TradeExplain = tradeType;
        record.Remark = tradeType;
        record.TradeMoney = signedAmount;
        record.Balance = balance;
        record.BalanceAmount = balance;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.TradeCurrency = record.Currency;
        ApplySignedAmountColumns(record, signedAmount);

        SetFlowRaw(record, "交易日期", dateText);
        SetFlowRaw(record, "记账日期", dateText);
        SetFlowRaw(record, "交易地点", tradePlace);
        SetFlowRaw(record, "交易类型", tradeType);
        SetFlowRaw(record, "借贷状态", direction);
        SetFlowRaw(record, "交易金额", FormatMoney(signedAmount));
        SetFlowRaw(record, "余额", FormatMoney(balance.Value));
        SetFlowRaw(record, "摘要", tradeType);
        return true;
    }

    private static bool IsBocomPersonalHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易日期" or "交易地点" or "交易类型" or "借贷状态" or "交易金额" or "余额"
            or "Trans" or "Date" or "Trading" or "Place" or "Type" or "Dc" or "Flg" or "Amt" or "Balance";
    }

    private static bool IsBocomPersonalFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return Regex.IsMatch(value, @"^第\s*\d+\s*页")
            || Regex.IsMatch(value, @"^Page\s*\d+", RegexOptions.IgnoreCase)
            || value.StartsWith("交通银行", StringComparison.Ordinal)
            || value.StartsWith("客户服务热线", StringComparison.Ordinal);
    }

    private static IReadOnlyList<PdfPositionedRow> BuildCmbPersonalPositionedRows(IReadOnlyList<PdfTextWord> words)
    {
        return BuildPositionedRowsWithTopLead(
            words,
            CmbPersonalColumns,
            IsCmbPersonalHeaderWord,
            IsCmbPersonalFooterWord,
            @"^\d{4}-\d{2}-\d{2}$",
            95,
            75,
            20,
            joinCellWords: JoinCmbPersonalCellWords,
            minimumRowStartGap: 20);
    }

    private static bool IsCmbPersonalHeaderWord(PdfTextWord word)
    {
        return word.Text is "记账日期" or "货币" or "交易金额" or "联机余额" or "交易摘要" or "对手信息"
            or "Date" or "Currency" or "Transaction" or "Amount" or "Balance" or "Type" or "Counter" or "Party";
    }

    private static bool IsCmbPersonalFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return value is "合并" or "统计"
            || value.StartsWith("合并统计", StringComparison.Ordinal)
            || value.StartsWith("合并收入", StringComparison.Ordinal)
            || value.StartsWith("合并支出", StringComparison.Ordinal)
            || value.StartsWith("温馨提示", StringComparison.Ordinal)
            || Regex.IsMatch(value, @"^\d+/\d+$")
            || Regex.IsMatch(value, @"^[—-]{8,}$");
    }

    private static string JoinCmbPersonalCellWords(IEnumerable<PdfTextWord> words)
    {
        return CleanPdfValue(string.Join(' ', words
            .OrderBy(item => item.Top)
            .ThenBy(item => item.Left)
            .Select(item => item.Text)));
    }

    private static bool TryParseCmbPersonalPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var dateText = GetPositionedCell(row, "Date");
        var currency = CleanPdfValue(GetPositionedCell(row, "Currency")).ToUpperInvariant();
        var amountText = GetPositionedCell(row, "Amount").Replace('−', '-');
        var balanceText = GetPositionedCell(row, "Balance").Replace('−', '-');
        var summary = CollapseChineseSeparatedWords(GetPositionedCell(row, "Summary"));
        // Keep word boundaries until the name/account split is complete. Some long
        // merchant names end in a digit and the following account begins with one;
        // collapsing digit-separated words first would erase the only delimiter.
        var counterparty = CleanPdfValue(GetPositionedCell(row, "Counterparty"));
        if (!Regex.IsMatch(dateText, @"^\d{4}-\d{2}-\d{2}$")
            || !Regex.IsMatch(currency, @"^[A-Z]{3}$")
            || !IsPdfMoneyToken(amountText)
            || !IsPdfMoneyToken(balanceText))
        {
            return false;
        }

        var amount = ParseDoubleOrNull(amountText);
        var balance = ParseDoubleOrNull(balanceText);
        if (!amount.HasValue || !balance.HasValue)
        {
            return false;
        }

        var (oppositeName, oppositeAccount) = SplitCmbPersonalCounterparty(counterparty);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(dateText);
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.ProductType = summary;
        record.TradeExplain = summary;
        record.TradeMoney = amount;
        record.Balance = balance;
        record.BalanceAmount = balance;
        record.Currency = currency;
        record.TradeCurrency = currency;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.Remark = summary;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "记帐日期", dateText);
        SetFlowRaw(record, "记账日期", dateText);
        SetFlowRaw(record, "帐户代码", record.Account);
        SetFlowRaw(record, "货币", currency);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "联机余额", balanceText);
        SetFlowRaw(record, "摘要代码", summary);
        SetFlowRaw(record, "对方姓名", oppositeName);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "银行摘要", summary);
        SetFlowRaw(record, "交易说明", summary);
        SetFlowRaw(record, "对手信息", counterparty);
        return true;
    }

    private static (string Name, string Account) SplitCmbPersonalCounterparty(string value)
    {
        var text = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty);
        }

        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var accountIndex = Array.FindLastIndex(tokens, IsCmbPersonalCounterpartyAccountToken);
        if (accountIndex < 0)
        {
            return (CollapseChineseSeparatedWords(text), string.Empty);
        }

        return (
            CollapseChineseSeparatedWords(string.Join(' ', tokens.Where((_, index) => index != accountIndex))),
            CollapseChineseSeparatedWords(tokens[accountIndex]));
    }

    private static bool IsCmbPersonalCounterpartyAccountToken(string value)
    {
        var token = CleanPdfValue(value);
        var plain = token
            .Replace("*", string.Empty, StringComparison.Ordinal)
            .Replace("/", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        return plain.Length >= 6
            && plain.Any(char.IsDigit)
            && Regex.IsMatch(token, @"^[0-9A-Za-z*\/-]+$");
    }

    private static void ApplyCmbPersonalOpeningBalances(
        BankUser user,
        Bank bank,
        IReadOnlyList<FlowRecord> records)
    {
        var openingBalances = records
            .Where(record => record.TradeMoney.HasValue && record.Balance.HasValue)
            .GroupBy(record => FirstNotBlank(record.Currency, "CNY"), StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Currency = group.Key.ToUpperInvariant(),
                OpeningBalance = Math.Round(
                    group.First().Balance!.Value - group.First().TradeMoney!.Value,
                    2,
                    MidpointRounding.AwayFromZero)
            })
            .ToList();
        if (openingBalances.Count == 0)
        {
            return;
        }

        foreach (var item in openingBalances)
        {
            user[$"期初余额_{item.Currency}"] = FormatMoney(item.OpeningBalance);
        }

        var preferred = openingBalances.FirstOrDefault(item => item.Currency == "CNY") ?? openingBalances[0];
        SetUserNamed(user, bank, "期初余额", FormatMoney(preferred.OpeningBalance));
    }

    private static bool ParseCmbCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Where(item => item.PageNumber == 1).Take(120))
        {
            var text = CleanPdfValue(line.Text);
            var standaloneBranchMatch = Regex.Match(text, @"^开户银行[:：]\s*(?<branch>.+)$");
            if (standaloneBranchMatch.Success)
            {
                SetUserNamed(user, bank, "开户银行", standaloneBranchMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "网点名称", standaloneBranchMatch.Groups["branch"].Value);
                parsedUser = true;
            }

            var periodMatch = Regex.Match(text, @"^账单所属期间[:：]\s*(?<start>\d{8})\s+(?<end>\d{8})$");
            if (periodMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", FormatCompactDate(periodMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "截止日期", FormatCompactDate(periodMatch.Groups["end"].Value));
                parsedUser = true;
            }

            var branchMatch = Regex.Match(text, @"开户银行[:：]\s*(?<branch>.+?)\s+账单所属期间[:：]\s*(?<start>\d{8})\s+(?<end>\d{8})");
            if (branchMatch.Success)
            {
                SetUserNamed(user, bank, "开户银行", branchMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "网点名称", branchMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "起始日期", FormatCompactDate(branchMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "截止日期", FormatCompactDate(branchMatch.Groups["end"].Value));
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"账号[:：]\s*(?<account>\d+)\s+货币[:：]\s*(?<currency>\S+)");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "户口号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "账号序号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(accountMatch.Groups["currency"].Value));
                parsedUser = true;
            }

            var standaloneAccountMatch = Regex.Match(text, @"^账号[:：]\s*(?<account>\d+)$");
            if (standaloneAccountMatch.Success)
            {
                SetUserNamed(user, bank, "户口号", standaloneAccountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "账号序号", standaloneAccountMatch.Groups["account"].Value);
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"^货币[:：]\s*(?<currency>\S+)$");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(currencyMatch.Groups["currency"].Value));
                parsedUser = true;
            }

            var nameMatch = Regex.Match(text, @"账户名称[:：]\s*(?<name>.+?)\s+上页余额[:：]\s*(?<balance>[+-]?\d[\d,]*\.\d{2})");
            if (nameMatch.Success)
            {
                SetUserNamed(user, bank, "户口名称", nameMatch.Groups["name"].Value);
                if (decimal.TryParse(nameMatch.Groups["balance"].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var openingBalance))
                {
                    user.OpeningBalance = openingBalance;
                }

                parsedUser = true;
            }

            var standaloneNameMatch = Regex.Match(text, @"^账户名称[:：]\s*(?<name>.+)$");
            if (standaloneNameMatch.Success)
            {
                SetUserNamed(user, bank, "户口名称", standaloneNameMatch.Groups["name"].Value);
                parsedUser = true;
            }

            var standaloneBalanceMatch = Regex.Match(text, @"^上页余额[:：]\s*(?<balance>[+-]?\d[\d,]*\.\d{2})$");
            if (standaloneBalanceMatch.Success
                && decimal.TryParse(standaloneBalanceMatch.Groups["balance"].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var standaloneOpeningBalance))
            {
                user.OpeningBalance = standaloneOpeningBalance;
                parsedUser = true;
            }
        }

        var positionedRows = BuildCmbCorporatePositionedRows(document.Words);
        foreach (var row in positionedRows)
        {
            if (TryParseCmbCorporatePositionedRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        if (result.FlowRecords.Count > 0)
        {
            return parsedUser;
        }

        foreach (var group in GroupCmbCorporateRecords(lines))
        {
            if (TryParseCmbCorporateRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else if (GroupContainsMoney(group))
            {
                AddParseWarning(result, group, "该招行对公流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParseBocCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(160))
        {
            var text = CleanPdfValue(line.Text);
            var accountMatch = Regex.Match(text, @"账号\s+(?<account>\S+)\s+账户名称\s+(?<name>.+?)\s+开户行\s+(?<branch>.+?)\s+起始日期(?<start>\d{8})");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "账户名称", accountMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "开户行", accountMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "起始日期", FormatCompactDate(accountMatch.Groups["start"].Value));
                parsedUser = true;
            }

            var endMatch = Regex.Match(text, @"截止日期\s+(?<end>\d{8})");
            if (endMatch.Success)
            {
                SetUserNamed(user, bank, "截止日期", FormatCompactDate(endMatch.Groups["end"].Value));
                parsedUser = true;
            }

            var currencyMatch = Regex.Match(text, @"币种\s+(?<currency>\S+)");
            if (currencyMatch.Success)
            {
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(currencyMatch.Groups["currency"].Value));
                parsedUser = true;
            }

            var openingBalanceMatch = Regex.Match(text, @"承前页余额\s+(?<balance>[+-]?\d[\d,]*\.\d{2})");
            if (openingBalanceMatch.Success && decimal.TryParse(openingBalanceMatch.Groups["balance"].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var openingBalance))
            {
                user.OpeningBalance = openingBalance;
                parsedUser = true;
            }
        }

        foreach (var row in BuildBocCorporateRows(lines))
        {
            if (TryParseBocCorporateRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        return parsedUser;
    }

    private static bool ParseCiticCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(120))
        {
            var text = CleanPdfValue(line.Text);
            var rangeMatch = Regex.Match(text, @"查询周期：(?<start>\d{4}-\d{2}-\d{2})\s+[—-]+\s+(?<end>\d{4}-\d{2}-\d{2})\s+币种：(?<currency>\S+)\s+查询时间：(?<print>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "起始日期", rangeMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "截止日期", rangeMatch.Groups["end"].Value);
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(rangeMatch.Groups["currency"].Value));
                SetUserNamed(user, bank, "制表日期", rangeMatch.Groups["print"].Value);
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"账户：(?<account>[^/]+)/(?<name>.+)$");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "户名", accountMatch.Groups["name"].Value);
                parsedUser = true;
            }
        }

        foreach (var row in BuildPositionedRows(
            document.Words,
            CiticCorporateColumns,
            IsCiticCorporateHeaderWord,
            IsCiticCorporateFooterWord,
            @"^\d{4}-\d{2}-\d{2}$",
            90,
            168))
        {
            if (TryParseCiticCorporateRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        return parsedUser;
    }

    private static bool ParseIcbcCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var accountMatch = Regex.Match(text, @"账号：\s*(?<account>\S+)\s+币种：\s*(?<currency>\S+)");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(accountMatch.Groups["currency"].Value));
                parsedUser = true;
            }

            var userMatch = Regex.Match(text, @"本方账号户名：\s*(?<name>.+?)\s+本方账号开户行：\s*(?<branch>.+?)\s+时间范围：\s*(?<start>\d{8})\s*-\s*(?<end>\d{8})");
            if (userMatch.Success)
            {
                SetUserNamed(user, bank, "户名", userMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "章内支行", userMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "开始日期", FormatCompactDate(userMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "结束日期", FormatCompactDate(userMatch.Groups["end"].Value));
                SetUserNamed(user, bank, "交易日期", FormatCompactDate(userMatch.Groups["start"].Value));
                parsedUser = true;
            }
        }

        foreach (var row in BuildPositionedRowsWithTopLead(
            document.Words,
            IcbcCorporateDebitCreditColumns,
            IsIcbcCorporateDebitCreditHeaderWord,
            IsIcbcCorporateFooterWord,
            @"^\d{8}$",
            74,
            64,
            12))
        {
            if (TryParseIcbcCorporateDebitCreditRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        return parsedUser;
    }

    private static bool ParseEverbrightCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var rangeMatch = Regex.Match(text, @"查询日期：(?<print>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})\s+交易日期：(?<start>\d{8})-(?<end>\d{8})");
            if (rangeMatch.Success)
            {
                SetUserNamed(user, bank, "打印时间", rangeMatch.Groups["print"].Value);
                SetUserNamed(user, bank, "起始日期", FormatCompactDate(rangeMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "结束日期", FormatCompactDate(rangeMatch.Groups["end"].Value));
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"账号：(?<account>\S+)\s+账户名称：(?<name>.+)$");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "账户名", accountMatch.Groups["name"].Value);
                parsedUser = true;
            }
        }

        foreach (var group in GroupEverbrightCorporateRecords(lines))
        {
            if (TryParseEverbrightCorporateRecord(group, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else if (GroupContainsMoney(group))
            {
                AddParseWarning(result, group, "该光大对公流水行未能按专用模板解析。");
            }
        }

        return parsedUser;
    }

    private static bool ParsePsbcCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var header = ParsePsbcCorporateHeader(document);
        SetUserNamed(user, bank, "客户账口", header.AccountNo);
        SetUserNamed(user, bank, "账户名称", header.AccountName);
        SetUserNamed(user, bank, "打印日期", header.ExportTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        SetUserNamed(user, bank, "开始日期", header.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        SetUserNamed(user, bank, "结束日期", header.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        SetUserNamed(user, bank, "抬头", "中国邮政储蓄银行账户交易明细专用回单");
        user.AccountNo = header.AccountNo;
        user.AccountName = header.AccountName;
        user["收入总金额"] = FormatMoney(header.IncomeTotal);
        user["支出总金额"] = FormatMoney(header.ExpenseTotal);
        user["收入总笔数"] = header.IncomeCount.ToString(CultureInfo.InvariantCulture);
        user["支出总笔数"] = header.ExpenseCount.ToString(CultureInfo.InvariantCulture);

        var rows = BuildPsbcCorporateCellRows(document);
        if (rows.Count == 0)
        {
            throw new InvalidDataException(CreateUnsupportedPsbcCorporateLayoutMessage());
        }

        for (var index = 0; index < rows.Count; index++)
        {
            if (!TryParsePsbcCorporateRecord(rows[index], bank, user, out var record)
                || record.Index != index + 1)
            {
                throw new InvalidDataException(CreateUnsupportedPsbcCorporateLayoutMessage());
            }

            result.FlowRecords.Add(record);
        }

        ValidatePsbcCorporateTotalsAndBalances(user, bank, header, result.FlowRecords);
        ImportPsbcCorporateStamp(bank, user, document, result.FlowRecords);
        return true;
    }

    private static PsbcCorporateHeader ParsePsbcCorporateHeader(PdfExtractedDocument document)
    {
        var firstPage = document.Lines.FirstOrDefault()?.PageNumber ?? 1;
        var text = NormalizeTemplateSignatureText(string.Join("\n", document.Lines
            .Where(item => item.PageNumber == firstPage)
            .Take(100)
            .Select(item => item.Text)));
        var accountMatch = Regex.Match(text, @"账号[：:]?(?<account>\d{12,})户名[：:]?(?<name>.+?)收入总金额[：:]?");
        var totalsMatch = Regex.Match(text, @"收入总金额[：:]?(?<income>[\d,.]+)支出总金额[：:]?(?<expense>[\d,.]+)");
        var countsMatch = Regex.Match(text, @"收入总笔数[：:]?(?<income>\d+)笔?支出总笔数[：:]?(?<expense>\d+)笔?");
        var rangeMatch = Regex.Match(text, @"起止日期[：:]?(?<start>\d{4}[-./年]\d{1,2}[-./月]\d{1,2}日?)(?:至|[-~—])(?<end>\d{4}[-./年]\d{1,2}[-./月]\d{1,2}日?)");
        var exportMatch = Regex.Match(text, @"数据查询导出时间[：:]?(?<time>\d{4}[-./年]\d{1,2}[-./月]\d{1,2}日?\d{1,2}:\d{2}:\d{2})");
        if (!accountMatch.Success
            || !totalsMatch.Success
            || !countsMatch.Success
            || !rangeMatch.Success
            || !exportMatch.Success
            || !TryParsePsbcDate(rangeMatch.Groups["start"].Value, out var startDate)
            || !TryParsePsbcDate(rangeMatch.Groups["end"].Value, out var endDate)
            || !TryParsePsbcDateTime(exportMatch.Groups["time"].Value, out var exportTime)
            || ParseDoubleOrNull(totalsMatch.Groups["income"].Value) is not { } incomeTotal
            || ParseDoubleOrNull(totalsMatch.Groups["expense"].Value) is not { } expenseTotal
            || !int.TryParse(countsMatch.Groups["income"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var incomeCount)
            || !int.TryParse(countsMatch.Groups["expense"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var expenseCount))
        {
            throw new InvalidDataException(CreateUnsupportedPsbcCorporateLayoutMessage());
        }

        return new PsbcCorporateHeader(
            accountMatch.Groups["account"].Value,
            CleanPdfValue(accountMatch.Groups["name"].Value),
            incomeTotal,
            expenseTotal,
            incomeCount,
            expenseCount,
            startDate,
            endDate,
            exportTime);
    }

    private static bool TryParsePsbcDate(string value, out DateTime parsed)
    {
        var normalized = (value ?? string.Empty)
            .Replace('年', '-')
            .Replace('月', '-')
            .Replace("日", string.Empty, StringComparison.Ordinal)
            .Replace('.', '-')
            .Replace('/', '-');
        return DateTime.TryParseExact(
            normalized,
            ["yyyy-M-d", "yyyy-MM-dd"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out parsed);
    }

    private static bool TryParsePsbcDateTime(string value, out DateTime parsed)
    {
        var match = Regex.Match(value ?? string.Empty, @"(?<date>\d{4}[-./年]\d{1,2}[-./月]\d{1,2}日?)\s*(?<time>\d{1,2}:\d{2}:\d{2})");
        if (match.Success && TryParsePsbcDate(match.Groups["date"].Value, out var date)
            && TimeSpan.TryParseExact(match.Groups["time"].Value, ["h\\:mm\\:ss", "hh\\:mm\\:ss"], CultureInfo.InvariantCulture, out var time))
        {
            parsed = date.Date + time;
            return true;
        }

        parsed = default;
        return false;
    }

    private static IReadOnlyList<PsbcCorporateCellRow> BuildPsbcCorporateCellRows(PdfExtractedDocument document)
    {
        var rows = new List<PsbcCorporateCellRow>();
        foreach (var pageGroup in document.TableCells
            .GroupBy(item => item.PageNumber)
            .OrderBy(group => group.Key))
        {
            var pageCells = GetPsbcCorporatePageCells(pageGroup);
            var pageCharacters = document.Characters
                .Where(item => item.PageNumber == pageGroup.Key)
                .ToList();
            var anchors = pageCells
                .Where(item => item.Left < 70d)
                .Select(item => new
                {
                    Box = item,
                    Text = ExtractPsbcCorporateCellText(pageCharacters, item)
                })
                .Where(item => Regex.IsMatch(item.Text, @"^\d+$"))
                .OrderBy(item => item.Box.Top)
                .ToList();
            if (anchors.Count == 0)
            {
                continue;
            }

            foreach (var anchor in anchors)
            {
                var rowBoxes = pageCells
                    .Where(item => Math.Abs(item.Top - anchor.Box.Top) <= 0.75d
                        && Math.Abs(item.Bottom - anchor.Box.Bottom) <= 0.75d)
                    .OrderBy(item => item.Left)
                    .ToList();
                if (rowBoxes.Count != PsbcCorporateColumnHeaders.Length)
                {
                    throw new InvalidDataException(CreateUnsupportedPsbcCorporateLayoutMessage());
                }

                rows.Add(new PsbcCorporateCellRow(
                    pageGroup.Key,
                    anchor.Box.Top,
                    rowBoxes.Select(item => ExtractPsbcCorporateCellText(pageCharacters, item)).ToList()));
            }
        }

        return rows;
    }

    private static bool HasPsbcCorporateTableHeader(PdfExtractedDocument document)
    {
        foreach (var pageGroup in document.TableCells.GroupBy(item => item.PageNumber))
        {
            var pageCells = GetPsbcCorporatePageCells(pageGroup);
            var pageCharacters = document.Characters.Where(item => item.PageNumber == pageGroup.Key).ToList();
            if (HasPsbcCorporateTableHeader(pageCells, pageCharacters))
            {
                return true;
            }
        }

        return false;
    }

    private static List<PdfTableCellBox> GetPsbcCorporatePageCells(IEnumerable<PdfTableCellBox> pageCells)
    {
        return pageCells
            .Where(item => item.Right - item.Left is >= 20d and <= 200d)
            .GroupBy(item => new
            {
                Left = Math.Round(item.Left, 1),
                Right = Math.Round(item.Right, 1),
                Top = Math.Round(item.Top, 1),
                Bottom = Math.Round(item.Bottom, 1)
            })
            .Select(group => group.First())
            .ToList();
    }

    private static bool HasPsbcCorporateTableHeader(
        IReadOnlyList<PdfTableCellBox> pageCells,
        IReadOnlyList<PdfTextWord> pageCharacters)
    {
        return pageCells
            .GroupBy(item => new { Top = Math.Round(item.Top, 1), Bottom = Math.Round(item.Bottom, 1) })
            .Select(group => group.OrderBy(item => item.Left).ToList())
            .Where(group => group.Count == PsbcCorporateColumnHeaders.Length)
            .Any(group => group
                .Select((box, index) => string.Equals(
                    NormalizeTemplateSignatureText(ExtractPsbcCorporateCellText(pageCharacters, box)),
                    PsbcCorporateColumnHeaders[index],
                    StringComparison.Ordinal))
                .All(matches => matches));
    }

    private static string ExtractPsbcCorporateCellText(
        IReadOnlyList<PdfTextWord> pageCharacters,
        PdfTableCellBox box)
    {
        var characters = pageCharacters
            .Where(item => GetHorizontalCenter(item) >= box.Left - 0.2d
                && GetHorizontalCenter(item) <= box.Right + 0.2d
                && ((item.Top + item.Bottom) / 2d) >= box.Top - 0.2d
                && ((item.Top + item.Bottom) / 2d) <= box.Bottom + 0.2d)
            .OrderBy(item => (item.Top + item.Bottom) / 2d)
            .ThenBy(item => item.Left)
            .ToList();
        if (characters.Count == 0)
        {
            return string.Empty;
        }

        var lines = new List<List<PdfTextWord>>();
        foreach (var character in characters)
        {
            var center = (character.Top + character.Bottom) / 2d;
            if (lines.Count == 0
                || Math.Abs(lines[^1].Average(item => (item.Top + item.Bottom) / 2d) - center) > 5d)
            {
                lines.Add([character]);
            }
            else
            {
                lines[^1].Add(character);
            }
        }

        return CleanPdfValue(string.Concat(lines.SelectMany(line => line.OrderBy(item => item.Left)).Select(item => item.Text)));
    }

    private static bool TryParsePsbcCorporateRecord(
        PsbcCorporateCellRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (row.Cells.Count != PsbcCorporateColumnHeaders.Length
            || !int.TryParse(row.Cells[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence)
            || sequence <= 0
            || !TryParsePsbcDateTime(row.Cells[1], out var transactionTime)
            || !TryParsePsbcDate(row.Cells[2], out var bookingDate)
            || ParseDoubleOrNull(row.Cells[5]) is not { } balance
            || ParseDoubleOrNull(row.Cells[3]) is not { } debit
            || ParseDoubleOrNull(row.Cells[4]) is not { } credit
            || (Math.Abs(debit) > 0.005d) == (Math.Abs(credit) > 0.005d))
        {
            return false;
        }

        record.Index = sequence;
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = user.AccountNo;
        record.AccountTime = transactionTime;
        record.Balance = balance;
        record.BalanceAmount = balance;
        record.OppositeAccount = row.Cells[6];
        record.OppositeUsername = row.Cells[7];
        record.OppositeBank = row.Cells[8];
        record.Usage = row.Cells[9];
        record.Remark = row.Cells[10];
        record.ProductBrief = row.Cells[11];
        record.ProductName = row.Cells[11];
        record.VoucherNum = row.Cells[12];
        record.SerialNum = row.Cells[12];
        record.LogNum = row.Cells[12];
        record.SequenceNum = sequence.ToString(CultureInfo.InvariantCulture);
        record.ReceiptNum = row.Cells[13];
        record.Currency = "人民币";
        record.ExtraFields["__PdfStatementOrder"] = sequence.ToString(CultureInfo.InvariantCulture);
        ApplyCorporateDebitCredit(record, row.Cells[3], row.Cells[4], "支出金额", "收入金额");

        for (var index = 0; index < PsbcCorporateColumnHeaders.Length; index++)
        {
            SetFlowRaw(record, PsbcCorporateColumnHeaders[index], row.Cells[index]);
        }
        SetFlowRaw(record, "交易日期", transactionTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        SetFlowRaw(record, "记账日期", bookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        SetFlowRaw(record, "凭证号码", record.VoucherNum);
        return record.TradeMoney.HasValue;
    }

    private static void ValidatePsbcCorporateTotalsAndBalances(
        BankUser user,
        Bank bank,
        PsbcCorporateHeader header,
        IReadOnlyList<FlowRecord> records)
    {
        var incomeRows = records.Count(item => item.IncomeAttribute == "收入");
        var expenseRows = records.Count(item => item.IncomeAttribute == "支出");
        var incomeTotal = records.Sum(item => item.CreditAmount ?? 0d);
        var expenseTotal = records.Sum(item => item.DebitAmount ?? 0d);
        if (records.Count != header.IncomeCount + header.ExpenseCount
            || incomeRows != header.IncomeCount
            || expenseRows != header.ExpenseCount
            || Math.Abs(incomeTotal - header.IncomeTotal) > 0.02d
            || Math.Abs(expenseTotal - header.ExpenseTotal) > 0.02d)
        {
            throw new InvalidDataException(CreateUnsupportedPsbcCorporateLayoutMessage());
        }

        var first = records[0];
        var openingBalance = Math.Round(
            first.Balance!.Value - first.TradeMoney!.Value,
            2,
            MidpointRounding.AwayFromZero);
        var previousBalance = openingBalance;
        foreach (var record in records)
        {
            var expected = Math.Round(previousBalance + record.TradeMoney!.Value, 2, MidpointRounding.AwayFromZero);
            if (!record.Balance.HasValue || Math.Abs(record.Balance.Value - expected) > 0.02d)
            {
                throw new InvalidDataException(CreateUnsupportedPsbcCorporateLayoutMessage());
            }

            previousBalance = record.Balance.Value;
        }

        SetUserNamed(user, bank, "期初余额", FormatMoney(openingBalance));
    }

    private static void ImportPsbcCorporateStamp(
        Bank bank,
        BankUser user,
        PdfExtractedDocument document,
        IReadOnlyList<FlowRecord> records)
    {
        var stampImage = document.Images
            .Where(item => item.PixelWidth >= 250
                && item.PixelHeight >= 150
                && item.PixelWidth > item.PixelHeight
                && item.PixelWidth <= item.PixelHeight * 2)
            .OrderByDescending(item => item.PixelWidth * item.PixelHeight)
            .FirstOrDefault();
        if (stampImage is null)
        {
            throw new InvalidDataException("当前邮政对公 PDF 未找到可识别的印章图片，无法识别章内支行和章内编码。");
        }

        var tessdataPath = Path.Combine(AppContext.BaseDirectory, "tessdata");
        if (!File.Exists(Path.Combine(tessdataPath, "chi_sim.traineddata")))
        {
            throw new InvalidDataException("本地印章 OCR 模型缺失，无法识别邮政对公章内支行。");
        }

        try
        {
            var flattenedPng = FlattenCcbStampImage(stampImage.PngData);
            using var flattened = TesseractOCR.Pix.Image.LoadFromMemory(flattenedPng);
            using var scaled = flattened.Scale(3f, 3f);
            using var engine = new Engine(tessdataPath, Language.ChineseSimplified, EngineMode.LstmOnly);
            var branch = string.Empty;
            foreach (var region in new[]
            {
                CreateCcbStampRegion(scaled.Width, scaled.Height, 0.18d, 0.40d, 0.64d, 0.24d),
                CreateCcbStampRegion(scaled.Width, scaled.Height, 0.12d, 0.36d, 0.76d, 0.30d)
            })
            {
                using var page = engine.Process(scaled, region, PageSegMode.SingleLine);
                branch = ExtractCcbStampBranch(page.Text);
                if (!string.IsNullOrWhiteSpace(branch))
                {
                    break;
                }
            }

            branch = ResolvePsbcStampBranch(branch, records);

            var code = RecognizePsbcStampCode(stampImage.PngData, tessdataPath);
            if (string.IsNullOrWhiteSpace(branch) || !Regex.IsMatch(code, @"^[A-Z0-9]{16}$"))
            {
                throw new InvalidDataException(
                    $"当前邮政对公 PDF 的印章未能完整识别，章内支行：{FirstNotBlank(branch, "未识别")}；章内编码：{FirstNotBlank(code, "未识别")}。");
            }

            SetUserNamed(user, bank, "章内支行", branch);
            SetUserNamed(user, bank, "章内编码", code);
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidDataException($"邮政对公印章识别失败：{ex.Message}", ex);
        }
    }

    private static string ResolvePsbcStampBranch(string ocrBranch, IReadOnlyList<FlowRecord> records)
    {
        if (string.IsNullOrWhiteSpace(ocrBranch))
        {
            return string.Empty;
        }

        var candidates = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in records.Select(item => item.OppositeBank).Where(item => !string.IsNullOrWhiteSpace(item)))
        {
            var normalized = CleanPdfValue(source);
            var companyIndex = normalized.LastIndexOf("有限公司", StringComparison.Ordinal);
            if (companyIndex >= 0)
            {
                normalized = normalized[(companyIndex + "有限公司".Length)..];
            }

            if (!Regex.IsMatch(normalized, @"(?:支行|分行|营业部)$"))
            {
                continue;
            }

            for (var start = 0; start < normalized.Length; start++)
            {
                var suffix = normalized[start..];
                if (suffix.Length is >= 4 and <= 14)
                {
                    candidates.Add(suffix);
                }
            }
        }

        var resolved = candidates
            .Select(item => new
            {
                Value = item,
                Distance = ComputeTextEditDistance(ocrBranch, item),
                LengthDifference = Math.Abs(ocrBranch.Length - item.Length)
            })
            .Where(item => item.LengthDifference <= 1 && item.Distance <= 2)
            .OrderBy(item => item.Distance)
            .ThenBy(item => item.LengthDifference)
            .ThenByDescending(item => item.Value.Length)
            .FirstOrDefault();
        return resolved?.Value ?? ocrBranch;
    }

    private static int ComputeTextEditDistance(string left, string right)
    {
        var previous = Enumerable.Range(0, right.Length + 1).ToArray();
        var current = new int[right.Length + 1];
        for (var leftIndex = 1; leftIndex <= left.Length; leftIndex++)
        {
            current[0] = leftIndex;
            for (var rightIndex = 1; rightIndex <= right.Length; rightIndex++)
            {
                var substitution = previous[rightIndex - 1]
                    + (left[leftIndex - 1] == right[rightIndex - 1] ? 0 : 1);
                current[rightIndex] = Math.Min(
                    Math.Min(previous[rightIndex] + 1, current[rightIndex - 1] + 1),
                    substitution);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    private static bool ParseCcbCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var layout = GetCcbCorporateLayout(BuildTemplateSignatureText(document));
        return layout switch
        {
            CcbCorporateLayout.PaperLedger => ParseCcbCorporatePaperLedgerPdf(bank, user, document, result),
            CcbCorporateLayout.AccountDetail => ParseCcbCorporateAccountDetailPdf(bank, user, document, result),
            _ => throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage())
        };
    }

    private static bool ParseCcbCorporatePaperLedgerPdf(
        Bank bank,
        BankUser user,
        PdfExtractedDocument document,
        PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var headerMatch = Regex.Match(
                text,
                @"币别[：:]\s*(?<currency>\S+)\s+账号[：:]\s*(?<account>[0-9A-Za-z]+)\s+账户名称[：:]\s*(?<name>.+?)\s+日期[：:]\s*(?<start>\d{8})\s*-\s*(?<end>\d{8})");
            if (headerMatch.Success)
            {
                SetUserNamed(user, bank, "币别", NormalizeCurrencyText(headerMatch.Groups["currency"].Value));
                SetUserNamed(user, bank, "账号", headerMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "账户名称", headerMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "开始日期", FormatCompactDate(headerMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "结束日期", FormatCompactDate(headerMatch.Groups["end"].Value));
                parsedUser = true;
            }

            var printMatch = Regex.Match(
                text,
                @"打印时间[：:]\s*(?<print>.+?)\s+打印机构[：:]\s*(?<branch>.*?)\s+打印柜员[：:]\s*(?<teller>\S*)\s+打印卡号[：:]\s*(?<card>\S*)$");
            if (printMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", NormalizePdfPrintTime(printMatch.Groups["print"].Value));
                SetUserNamed(user, bank, "打印机构", printMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "打印柜员", printMatch.Groups["teller"].Value);
                SetUserNamed(user, bank, "打印卡号", printMatch.Groups["card"].Value);
            }
        }

        if (!parsedUser)
        {
            throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
        }

        var rows = BuildCcbCorporateCellRows(document, CcbCorporateLayout.PaperLedger);
        if (rows.Count == 0)
        {
            throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
        }

        foreach (var row in rows)
        {
            if (TryParseCcbCorporatePaperLedgerRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
            else
            {
                throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
            }
        }

        ApplyCcbCorporateOpeningBalance(user, bank, result.FlowRecords);
        return parsedUser;
    }

    private static bool ParseCcbCorporateAccountDetailPdf(
        Bank bank,
        BankUser user,
        PdfExtractedDocument document,
        PdfImportResult result)
    {
        var parsedUser = false;
        foreach (var line in document.Lines.Take(80))
        {
            var text = CleanPdfValue(line.Text);
            var headerMatch = Regex.Match(text, @"本方户名[：:]\s*(?<name>.+?)\s+查询时间段[：:]\s*(?<start>\d{8})\s*-\s*(?<end>\d{8})\s+打印日期[：:]\s*(?<print>.+)$");
            if (!headerMatch.Success)
            {
                continue;
            }

            SetUserNamed(user, bank, "账户名称", headerMatch.Groups["name"].Value);
            SetUserNamed(user, bank, "开始日期", FormatCompactDate(headerMatch.Groups["start"].Value));
            SetUserNamed(user, bank, "结束日期", FormatCompactDate(headerMatch.Groups["end"].Value));
            SetUserNamed(user, bank, "打印日期", headerMatch.Groups["print"].Value);
            parsedUser = true;
        }

        if (!parsedUser)
        {
            throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
        }

        TryImportCcbCorporateStamp(bank, user, document, result);

        var rows = BuildCcbCorporateCellRows(document, CcbCorporateLayout.AccountDetail);
        if (rows.Count == 0)
        {
            throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
        }

        foreach (var row in rows)
        {
            if (TryParseCcbCorporateAccountDetailRecord(row, bank, user, out var record))
            {
                if (string.IsNullOrWhiteSpace(user.AccountNo) && !string.IsNullOrWhiteSpace(record.Account))
                {
                    SetUserNamed(user, bank, "账号", record.Account);
                }

                result.FlowRecords.Add(record);
            }
            else
            {
                throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
            }
        }

        ApplyCcbCorporateOpeningBalance(user, bank, result.FlowRecords);
        return parsedUser;
    }

    private static void TryImportCcbCorporateStamp(
        Bank bank,
        BankUser user,
        PdfExtractedDocument document,
        PdfImportResult result)
    {
        var stampImage = document.Images
            .Where(item => item.PixelWidth >= 250
                && item.PixelHeight >= 250
                && Math.Abs(item.PixelWidth - item.PixelHeight) <= Math.Max(item.PixelWidth, item.PixelHeight) * 0.2d)
            .OrderByDescending(item => item.PixelWidth * item.PixelHeight)
            .FirstOrDefault();
        if (stampImage is null)
        {
            AddCcbCorporateStampWarning(result, "PDF 中未找到可识别的印章图片，章内支行和章内编码未导入。");
            return;
        }

        var tessdataPath = Path.Combine(AppContext.BaseDirectory, "tessdata");
        if (!File.Exists(Path.Combine(tessdataPath, "chi_sim.traineddata"))
            || !File.Exists(Path.Combine(tessdataPath, "eng.traineddata")))
        {
            AddCcbCorporateStampWarning(result, "本地印章 OCR 模型缺失，章内支行和章内编码未导入。");
            return;
        }

        try
        {
            using var stamp = TesseractOCR.Pix.Image.LoadFromMemory(stampImage.PngData);
            using var branchEngine = new Engine(tessdataPath, Language.ChineseSimplified, EngineMode.LstmOnly);
            var branch = string.Empty;
            foreach (var region in new[]
            {
                CreateCcbStampRegion(stamp.Width, stamp.Height, 0.10d, 0.32d, 0.80d, 0.20d),
                CreateCcbStampRegion(stamp.Width, stamp.Height, 0.162d, 0.309d, 0.676d, 0.235d),
                CreateCcbStampRegion(stamp.Width, stamp.Height, 0.176d, 0.353d, 0.647d, 0.162d)
            })
            {
                using var branchPage = branchEngine.Process(stamp, region, PageSegMode.SingleLine);
                branch = ExtractCcbStampBranch(branchPage.Text);
                if (!string.IsNullOrWhiteSpace(branch))
                {
                    break;
                }
            }

            var flattenedPng = FlattenCcbStampImage(stampImage.PngData);
            using var flattenedStamp = TesseractOCR.Pix.Image.LoadFromMemory(flattenedPng);
            using var scaledStamp = flattenedStamp.Scale(3f, 3f);
            using var codeEngine = new Engine(tessdataPath, Language.English, EngineMode.LstmOnly);
            codeEngine.SetVariable("tessedit_char_whitelist", "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789");
            using var codePage = codeEngine.Process(
                scaledStamp,
                CreateCcbStampRegion(scaledStamp.Width, scaledStamp.Height, 0.176d, 0.676d, 0.647d, 0.088d),
                PageSegMode.RawLine);
            var code = NormalizeCcbStampCode(codePage.Text);

            if (!string.IsNullOrWhiteSpace(branch))
            {
                SetUserNamed(user, bank, "章内支行", branch);
            }

            if (!string.IsNullOrWhiteSpace(code))
            {
                SetUserNamed(user, bank, "章内编码", code);
            }

            if (string.IsNullOrWhiteSpace(branch) || string.IsNullOrWhiteSpace(code))
            {
                AddCcbCorporateStampWarning(
                    result,
                    $"印章图片未能完整识别，章内支行：{FirstNotBlank(branch, "未识别")}；章内编码：{FirstNotBlank(code, "未识别")}。请在导入预览中核对。",
                    stampImage.PageNumber);
            }
        }
        catch (Exception ex)
        {
            AddCcbCorporateStampWarning(result, $"印章图片 OCR 失败，章内支行和章内编码未导入：{ex.Message}", stampImage.PageNumber);
        }
    }

    private static TesseractOCR.Rect CreateCcbStampRegion(
        int width,
        int height,
        double leftRatio,
        double topRatio,
        double widthRatio,
        double heightRatio)
    {
        return new TesseractOCR.Rect(
            Math.Max(0, (int)Math.Round(width * leftRatio)),
            Math.Max(0, (int)Math.Round(height * topRatio)),
            Math.Max(1, (int)Math.Round(width * widthRatio)),
            Math.Max(1, (int)Math.Round(height * heightRatio)));
    }

    private static string ExtractCcbStampBranch(string value)
    {
        return Regex.Matches(value ?? string.Empty, @"[\u4e00-\u9fff]{2,}(?:支行|分行|营业部)")
            .Select(match => match.Value)
            .OrderByDescending(item => item.Length)
            .FirstOrDefault() ?? string.Empty;
    }

    private static string NormalizeCcbStampCode(string value)
    {
        var compact = Regex.Replace((value ?? string.Empty).ToUpperInvariant(), @"[^A-Z0-9]", string.Empty);
        var match = Regex.Match(compact, @"^(?<prefix>[A-Z]{6})(?<suffix>[A-Z0-9]{6})$");
        if (!match.Success)
        {
            return string.Empty;
        }

        var suffix = string.Concat(match.Groups["suffix"].Value.Select(character => character switch
        {
            'O' or 'Q' or 'D' => '0',
            'I' or 'L' => '1',
            'Z' => '2',
            'A' => '4',
            'S' => '5',
            'G' => '6',
            'T' => '7',
            'B' => '8',
            _ => character
        }));
        return Regex.IsMatch(suffix, @"^\d{6}$")
            ? match.Groups["prefix"].Value + suffix
            : string.Empty;
    }

    private static byte[] FlattenCcbStampImage(byte[] pngData)
    {
        using var input = new MemoryStream(pngData);
        var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var source = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0d);
        var sourceStride = source.PixelWidth * 4;
        var sourcePixels = new byte[sourceStride * source.PixelHeight];
        source.CopyPixels(sourcePixels, sourceStride, 0);

        var flattenedPixels = new byte[source.PixelWidth * source.PixelHeight];
        for (var index = 0; index < flattenedPixels.Length; index++)
        {
            var sourceIndex = index * 4;
            var blue = sourcePixels[sourceIndex];
            var green = sourcePixels[sourceIndex + 1];
            var red = sourcePixels[sourceIndex + 2];
            var alpha = sourcePixels[sourceIndex + 3];
            var isRedInk = alpha >= 24
                && red >= 60
                && red >= green + 20
                && red >= blue + 20;
            flattenedPixels[index] = isRedInk ? (byte)0 : (byte)255;
        }

        var flattened = BitmapSource.Create(
            source.PixelWidth,
            source.PixelHeight,
            96d,
            96d,
            PixelFormats.Gray8,
            null,
            flattenedPixels,
            source.PixelWidth);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(flattened));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private static string RecognizePsbcStampCode(byte[] pngData, string tessdataPath)
    {
        var mask = CreatePsbcRedInkMask(pngData);
        var left = Math.Max(0, (int)Math.Floor(mask.Width * 0.14d));
        var right = Math.Min(mask.Width - 1, (int)Math.Ceiling(mask.Width * 0.86d));
        var top = Math.Max(0, (int)Math.Floor(mask.Height * 0.75d));
        var bottom = Math.Min(mask.Height - 1, (int)Math.Ceiling(mask.Height * 0.89d));
        var components = FindPsbcStampGlyphComponents(mask, left, top, right, bottom)
            .Where(item => item.PixelCount >= 8 && item.Height >= 9 && item.Width is >= 2 and <= 20)
            .OrderBy(item => item.Left)
            .ToList();
        if (components.Count != 16)
        {
            return string.Empty;
        }

        var flattenedPng = FlattenCcbStampImage(pngData);
        using var flattened = TesseractOCR.Pix.Image.LoadFromMemory(flattenedPng);
        using var scaled = flattened.Scale(6f, 6f);
        using var ocrEngine = new Engine(tessdataPath, Language.English, EngineMode.LstmOnly);
        ocrEngine.SetVariable("tessedit_char_whitelist", "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789");
        var builder = new StringBuilder(16);
        foreach (var component in components)
        {
            var glyph = NormalizePsbcGlyph(mask, component);
            var ranked = PsbcStampCodeTemplates.Value
                .Select(item => new
                {
                    Character = item.Key,
                    Distance = item.Value.Min(template =>
                        ComputePsbcGlyphDistance(glyph, template)
                        + Math.Abs(component.Width / (double)component.Height - template.SourceAspectRatio) * 0.18d
                        + (glyph.HoleCount > 0 && template.HoleCount == 0 ? 0.70d : 0d))
                })
                .OrderBy(item => item.Distance)
                .ToList();
            var best = ranked[0];
            var padding = 2;
            var region = new TesseractOCR.Rect(
                Math.Max(0, (component.Left - padding) * 6),
                Math.Max(0, (component.Top - padding) * 6),
                Math.Min(scaled.Width - Math.Max(0, (component.Left - padding) * 6), (component.Width + padding * 2) * 6),
                Math.Min(scaled.Height - Math.Max(0, (component.Top - padding) * 6), (component.Height + padding * 2) * 6));
            using var ocrPage = ocrEngine.Process(scaled, region, PageSegMode.SingleChar);
            var ocrCharacter = Regex.Replace((ocrPage.Text ?? string.Empty).ToUpperInvariant(), @"[^A-Z0-9]", string.Empty);
            if (best.Distance > 0.72d)
            {
                return string.Empty;
            }

            var selectedCharacter = ocrCharacter.Length == 1
                && ocrPage.MeanConfidence >= 0.84f
                && ranked.Take(3).Any(item => item.Character == ocrCharacter[0])
                    ? ocrCharacter[0]
                    : best.Character;
            builder.Append(selectedCharacter);
        }

        return builder.ToString();
    }

    private static PsbcBinaryMask CreatePsbcRedInkMask(byte[] pngData)
    {
        using var input = new MemoryStream(pngData);
        var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var source = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0d);
        var stride = source.PixelWidth * 4;
        var sourcePixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(sourcePixels, stride, 0);
        var pixels = new bool[source.PixelWidth * source.PixelHeight];
        for (var index = 0; index < pixels.Length; index++)
        {
            var sourceIndex = index * 4;
            var blue = sourcePixels[sourceIndex];
            var green = sourcePixels[sourceIndex + 1];
            var red = sourcePixels[sourceIndex + 2];
            var alpha = sourcePixels[sourceIndex + 3];
            pixels[index] = alpha >= 24
                && red >= 60
                && red >= green + 20
                && red >= blue + 20;
        }

        return new PsbcBinaryMask(source.PixelWidth, source.PixelHeight, pixels);
    }

    private static IReadOnlyList<PsbcGlyphComponent> FindPsbcStampGlyphComponents(
        PsbcBinaryMask mask,
        int left,
        int top,
        int right,
        int bottom)
    {
        var visited = new bool[mask.Pixels.Length];
        var components = new List<PsbcGlyphComponent>();
        var queue = new Queue<(int X, int Y)>();
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                var startIndex = y * mask.Width + x;
                if (visited[startIndex] || !mask.Pixels[startIndex])
                {
                    continue;
                }

                visited[startIndex] = true;
                queue.Enqueue((x, y));
                var minX = x;
                var maxX = x;
                var minY = y;
                var maxY = y;
                var count = 0;
                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    count++;
                    minX = Math.Min(minX, current.X);
                    maxX = Math.Max(maxX, current.X);
                    minY = Math.Min(minY, current.Y);
                    maxY = Math.Max(maxY, current.Y);
                    for (var offsetY = -1; offsetY <= 1; offsetY++)
                    {
                        for (var offsetX = -1; offsetX <= 1; offsetX++)
                        {
                            if (offsetX == 0 && offsetY == 0)
                            {
                                continue;
                            }

                            var nextX = current.X + offsetX;
                            var nextY = current.Y + offsetY;
                            if (nextX < left || nextX > right || nextY < top || nextY > bottom)
                            {
                                continue;
                            }

                            var nextIndex = nextY * mask.Width + nextX;
                            if (!visited[nextIndex] && mask.Pixels[nextIndex])
                            {
                                visited[nextIndex] = true;
                                queue.Enqueue((nextX, nextY));
                            }
                        }
                    }
                }

                components.Add(new PsbcGlyphComponent(minX, minY, maxX, maxY, count));
            }
        }

        return components;
    }

    private static PsbcBinaryGlyph NormalizePsbcGlyph(PsbcBinaryMask mask, PsbcGlyphComponent component)
    {
        var source = new bool[component.Width * component.Height];
        for (var y = 0; y < component.Height; y++)
        {
            for (var x = 0; x < component.Width; x++)
            {
                source[y * component.Width + x] = mask.Pixels[(component.Top + y) * mask.Width + component.Left + x];
            }
        }

        return NormalizePsbcGlyph(source, component.Width, component.Height);
    }

    private static PsbcBinaryGlyph NormalizePsbcGlyph(bool[] source, int sourceWidth, int sourceHeight)
    {
        const int width = 28;
        const int height = 36;
        const int padding = 2;
        var scale = Math.Min((width - padding * 2d) / sourceWidth, (height - padding * 2d) / sourceHeight);
        var targetWidth = Math.Max(1, (int)Math.Round(sourceWidth * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(sourceHeight * scale));
        var offsetX = (width - targetWidth) / 2;
        var offsetY = (height - targetHeight) / 2;
        var target = new bool[width * height];
        for (var y = 0; y < targetHeight; y++)
        {
            var sourceY = Math.Clamp((int)Math.Floor(y / scale), 0, sourceHeight - 1);
            for (var x = 0; x < targetWidth; x++)
            {
                var sourceX = Math.Clamp((int)Math.Floor(x / scale), 0, sourceWidth - 1);
                target[(offsetY + y) * width + offsetX + x] = source[sourceY * sourceWidth + sourceX];
            }
        }

        return new PsbcBinaryGlyph(
            width,
            height,
            target,
            sourceWidth / (double)sourceHeight,
            CountPsbcGlyphHoles(source, sourceWidth, sourceHeight));
    }

    private static int CountPsbcGlyphHoles(bool[] pixels, int width, int height)
    {
        var visited = new bool[pixels.Length];
        var queue = new Queue<(int X, int Y)>();
        var holes = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                if (pixels[index] || visited[index])
                {
                    continue;
                }

                visited[index] = true;
                queue.Enqueue((x, y));
                var touchesBorder = false;
                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    touchesBorder |= current.X == 0
                        || current.Y == 0
                        || current.X == width - 1
                        || current.Y == height - 1;
                    foreach (var offset in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    {
                        var nextX = current.X + offset.Item1;
                        var nextY = current.Y + offset.Item2;
                        if (nextX < 0 || nextX >= width || nextY < 0 || nextY >= height)
                        {
                            continue;
                        }

                        var nextIndex = nextY * width + nextX;
                        if (!pixels[nextIndex] && !visited[nextIndex])
                        {
                            visited[nextIndex] = true;
                            queue.Enqueue((nextX, nextY));
                        }
                    }
                }

                if (!touchesBorder)
                {
                    holes++;
                }
            }
        }

        return holes;
    }

    private static IReadOnlyDictionary<char, IReadOnlyList<PsbcBinaryGlyph>> CreatePsbcStampCodeTemplates()
    {
        const string characters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        return characters.ToDictionary(
            character => character,
            character => (IReadOnlyList<PsbcBinaryGlyph>)Enumerable.Range(16, 17)
                .Select(fontSize => RenderPsbcStampCodeTemplate(character, fontSize))
                .ToList());
    }

    private static PsbcBinaryGlyph RenderPsbcStampCodeTemplate(char character, double fontSize)
    {
        const int bitmapWidth = 52;
        const int bitmapHeight = 52;
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(Brushes.White, null, new System.Windows.Rect(0, 0, bitmapWidth, bitmapHeight));
            var text = new FormattedText(
                character.ToString(),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("SimSun"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                fontSize,
                Brushes.Black,
                1d);
            drawing.DrawText(text, new Point(4d, 2d));
        }

        var bitmap = new RenderTargetBitmap(bitmapWidth, bitmapHeight, 96d, 96d, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var stride = bitmapWidth * 4;
        var pixels = new byte[stride * bitmapHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        var binary = new bool[bitmapWidth * bitmapHeight];
        var minX = bitmapWidth;
        var maxX = -1;
        var minY = bitmapHeight;
        var maxY = -1;
        for (var y = 0; y < bitmapHeight; y++)
        {
            for (var x = 0; x < bitmapWidth; x++)
            {
                var index = y * bitmapWidth + x;
                var pixelIndex = index * 4;
                var isInk = pixels[pixelIndex + 3] >= 24
                    && pixels[pixelIndex] + pixels[pixelIndex + 1] + pixels[pixelIndex + 2] < 650;
                binary[index] = isInk;
                if (!isInk)
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        if (maxX < minX || maxY < minY)
        {
            throw new InvalidOperationException("无法创建邮政印章编码字形模板。");
        }

        var width = maxX - minX + 1;
        var height = maxY - minY + 1;
        var cropped = new bool[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                cropped[y * width + x] = binary[(minY + y) * bitmapWidth + minX + x];
            }
        }

        return NormalizePsbcGlyph(cropped, width, height);
    }

    private static double ComputePsbcGlyphDistance(PsbcBinaryGlyph source, PsbcBinaryGlyph template)
    {
        var best = double.MaxValue;
        for (var offsetY = -1; offsetY <= 1; offsetY++)
        {
            for (var offsetX = -1; offsetX <= 1; offsetX++)
            {
                var intersection = 0;
                var union = 0;
                for (var y = 0; y < source.Height; y++)
                {
                    for (var x = 0; x < source.Width; x++)
                    {
                        var sourceInk = source.Pixels[y * source.Width + x];
                        var templateX = x - offsetX;
                        var templateY = y - offsetY;
                        var templateInk = templateX >= 0
                            && templateX < template.Width
                            && templateY >= 0
                            && templateY < template.Height
                            && template.Pixels[templateY * template.Width + templateX];
                        if (sourceInk || templateInk)
                        {
                            union++;
                            if (sourceInk && templateInk)
                            {
                                intersection++;
                            }
                        }
                    }
                }

                if (union > 0)
                {
                    best = Math.Min(best, 1d - intersection / (double)union);
                }
            }
        }

        return best;
    }

    private static void AddCcbCorporateStampWarning(PdfImportResult result, string message, int? pageNumber = null)
    {
        result.Issues.Add(new PdfImportIssue
        {
            Severity = PdfImportIssueSeverity.Warning,
            PageNumber = pageNumber,
            Message = message
        });
    }

    private static bool ParseBocomCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        var bocomYear = string.Empty;
        var bocomMonth = string.Empty;
        for (var index = 0; index < Math.Min(lines.Count, 90); index++)
        {
            var line = lines[index];
            var text = CleanPdfValue(line.Text);
            var branchMatch = Regex.Match(text, @"开户机构：(?<branch>.+?)\s+币种：(?<currency>\S+)\s+年份：(?<year>\d{4})\s+月份：(?<month>\d{2})");
            if (branchMatch.Success)
            {
                SetUserNamed(user, bank, "支行名称", branchMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "分行", branchMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "年份", branchMatch.Groups["year"].Value);
                SetUserNamed(user, bank, "开始日期", $"{branchMatch.Groups["year"].Value}-{branchMatch.Groups["month"].Value}-01");
                SetUserNamed(user, bank, "结束日期", $"{branchMatch.Groups["year"].Value}-{branchMatch.Groups["month"].Value}-01");
                SetUserNamed(user, bank, "机构", "交通银行");
                user.Currency = NormalizeCurrencyText(branchMatch.Groups["currency"].Value);
                parsedUser = true;
            }

            if (text.StartsWith("开户机构：", StringComparison.Ordinal))
            {
                var branch = CleanPdfValue(text["开户机构：".Length..]);
                SetUserNamed(user, bank, "支行名称", branch);
                SetUserNamed(user, bank, "分行", branch);
                user["开户机构"] = branch;
                parsedUser = true;
            }

            var accountMatch = Regex.Match(text, @"账号：\s*(?<account>\S+)\s+户名：\s*(?<name>.+)$");
            if (accountMatch.Success)
            {
                SetUserNamed(user, bank, "账号", accountMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "单位名称", accountMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "存款人名称", accountMatch.Groups["name"].Value);
                user.AccountNo = CleanPdfValue(accountMatch.Groups["account"].Value);
                user.AccountName = CleanPdfValue(accountMatch.Groups["name"].Value);
                parsedUser = true;
            }

            if (text == "账号：" && index + 1 < lines.Count)
            {
                for (var nextIndex = index + 1; nextIndex < Math.Min(lines.Count, index + 5); nextIndex++)
                {
                    var nextText = CleanPdfValue(lines[nextIndex].Text);
                    var nextAccountMatch = Regex.Match(nextText, @"^(?<account>\d+)\s+(?<name>.+)$");
                    if (!nextAccountMatch.Success)
                    {
                        continue;
                    }

                    SetUserNamed(user, bank, "账号", nextAccountMatch.Groups["account"].Value);
                    SetUserNamed(user, bank, "单位名称", nextAccountMatch.Groups["name"].Value);
                    SetUserNamed(user, bank, "存款人名称", nextAccountMatch.Groups["name"].Value);
                    user.AccountNo = CleanPdfValue(nextAccountMatch.Groups["account"].Value);
                    user.AccountName = CleanPdfValue(nextAccountMatch.Groups["name"].Value);
                    parsedUser = true;
                    break;
                }
            }

            var yearMatch = Regex.Match(text, @"(?<year>20\d{2})\s*(?<currency>人民币|RMB)");
            if (yearMatch.Success)
            {
                bocomYear = yearMatch.Groups["year"].Value;
                SetUserNamed(user, bank, "年份", bocomYear);
                user.Currency = NormalizeCurrencyText(yearMatch.Groups["currency"].Value);
                parsedUser = true;
            }

            var monthMatch = Regex.Match(text, @"(?<month>\d{2})月份：?");
            if (monthMatch.Success)
            {
                bocomMonth = monthMatch.Groups["month"].Value;
                parsedUser = true;
            }
        }

        if (Regex.IsMatch(bocomYear, @"^\d{4}$") && Regex.IsMatch(bocomMonth, @"^\d{2}$"))
        {
            var startText = $"{bocomYear}-{bocomMonth}-01";
            SetUserNamed(user, bank, "开始日期", startText);
            if (DateTime.TryParseExact(startText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startDate))
            {
                SetUserNamed(user, bank, "结束日期", startDate.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
        }

        foreach (var row in BuildPositionedRowsWithTopLead(
            BuildBocomCorporatePositionedWords(document),
            BocomCorporateColumns,
            IsBocomCorporateHeaderWord,
            IsBocomCorporateFooterWord,
            @"^\d+$",
            42,
            126,
            10,
            joinCellWords: JoinBocomCorporateCharacterWords))
        {
            if (TryParseBocomCorporateRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        NormalizeBocomCorporateWrappedCells(result.FlowRecords);

        if (user.OpeningBalance == 0 && result.FlowRecords.FirstOrDefault() is { Balance: { } firstBalance } firstRecord)
        {
            var openingBalance = firstBalance
                + (firstRecord.DebitAmount ?? 0)
                - (firstRecord.CreditAmount ?? 0);
            user.OpeningBalance = (decimal)openingBalance;
            SetUserNamed(user, bank, "期初余额", openingBalance.ToString("0.00", CultureInfo.InvariantCulture));
        }

        return parsedUser;
    }

    private static bool ParseCmbcCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(90))
        {
            var text = CleanPdfValue(line.Text);
            var printMatch = Regex.Match(
                text,
                @"打印渠道[：:]\s*(?<channel>.*?)\s+打印柜员[：:]\s*(?<operator>.*?)\s+打印时间[：:]\s*(?<print>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            if (printMatch.Success)
            {
                SetUserNamed(user, bank, "打印日期", printMatch.Groups["print"].Value);
                SetUserNamed(user, bank, "打印柜员", printMatch.Groups["operator"].Value);
                SetUserNamed(user, bank, "打印渠道", printMatch.Groups["channel"].Value);
                parsedUser = true;
            }

            var customerMatch = Regex.Match(text, @"客户名称:\s*(?<name>.+?)\s+客户账号:(?<account>\S+)\s+币种:(?<currency>\S+)");
            if (customerMatch.Success)
            {
                SetUserNamed(user, bank, "客户名称", customerMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "客户账号", customerMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "账户账号", customerMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(customerMatch.Groups["currency"].Value));
                parsedUser = true;
            }

            var branchMatch = Regex.Match(text, @"开户机构:\s*(?<branch>.+?)\s+起止日期:(?<start>\d{4}/\d{2}/\d{2})-(?<end>\d{4}/\d{2}/\d{2})");
            if (branchMatch.Success)
            {
                SetUserNamed(user, bank, "开户机构", branchMatch.Groups["branch"].Value);
                SetUserNamed(user, bank, "起始日期", branchMatch.Groups["start"].Value);
                SetUserNamed(user, bank, "终止日期", branchMatch.Groups["end"].Value);
                parsedUser = true;
            }
        }

        foreach (var row in BuildPositionedRowsWithTopLead(
            document.Words,
            CmbcCorporateColumns,
            IsCmbcCorporateHeaderWord,
            IsCmbcCorporateFooterWord,
            @"^\d{4}/\d{2}/\d{2}$",
            62,
            104,
            4))
        {
            if (TryParseCmbcCorporateRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        return parsedUser;
    }

    private static bool ParseAbcCorporatePdf(Bank bank, BankUser user, PdfExtractedDocument document, PdfImportResult result)
    {
        var parsedUser = false;
        var lines = document.Lines.ToList();
        foreach (var line in lines.Take(60))
        {
            var text = CleanPdfValue(line.Text);
            var headerMatch = Regex.Match(text, @"账号:(?<account>\S+)\s+户名:(?<name>.+?)\s+币种:(?<currency>\S+)\s+起止日期:\s*(?<start>\d{4}年\d{2}月\d{2}日)\s*-\s*(?<end>\d{4}年\d{2}月\d{2}日)");
            if (headerMatch.Success)
            {
                SetUserNamed(user, bank, "账号", headerMatch.Groups["account"].Value);
                SetUserNamed(user, bank, "户名", headerMatch.Groups["name"].Value);
                SetUserNamed(user, bank, "币种", NormalizeCurrencyText(headerMatch.Groups["currency"].Value));
                SetUserNamed(user, bank, "起始日期", NormalizeChineseDate(headerMatch.Groups["start"].Value));
                SetUserNamed(user, bank, "终止日期", NormalizeChineseDate(headerMatch.Groups["end"].Value));
                parsedUser = true;
            }
        }

        foreach (var row in BuildPositionedRowsWithTopLead(
            document.Words,
            AbcCorporateColumns,
            IsAbcCorporateHeaderWord,
            IsAbcCorporateFooterWord,
            @"^\d{4}-\d{2}-\d{2}$",
            82,
            72,
            14))
        {
            if (TryParseAbcCorporateRecord(row, bank, user, out var record))
            {
                result.FlowRecords.Add(record);
            }
        }

        return parsedUser;
    }

    private static bool TryParseIcbcCorporateRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = GetPositionedCell(row, "Date");
        var time = GetPositionedCell(row, "Time");
        var amountText = GetPositionedCell(row, "Amount");
        var balanceText = GetPositionedCell(row, "Balance");
        var direction = GetPositionedCell(row, "Direction");
        if (!Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$")
            || !Regex.IsMatch(time, @"^\d{2}:\d{2}:\d{2}$")
            || string.IsNullOrWhiteSpace(amountText))
        {
            return false;
        }

        var summary = FirstNotBlank(GetPositionedCell(row, "Summary"), GetPositionedCell(row, "Usage"), GetPositionedCell(row, "Remark"));
        var usage = GetPositionedCell(row, "Usage");
        var remark = GetPositionedCell(row, "Remark");
        var oppositeName = GetPositionedCell(row, "OppositeName");
        var oppositeAccount = GetPositionedCell(row, "OppositeAccount");
        var oppositeBankNo = GetPositionedCell(row, "OppositeBankNo");

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.ProductType = summary;
        record.ProductName = summary;
        record.ProductBrief = summary;
        record.Usage = usage;
        record.Remark = remark;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.OppositeBank = oppositeBankNo;
        record.NetNum = oppositeBankNo;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(
            record,
            direction.Contains("借", StringComparison.Ordinal) ? amountText : string.Empty,
            direction.Contains("贷", StringComparison.Ordinal) ? amountText : string.Empty,
            "借方发生额",
            "贷方发生额",
            direction);

        SetFlowRaw(record, "日期", $"{date} {time}");
        SetFlowRaw(record, "交易时间", $"{date} {time}");
        SetFlowRaw(record, "借贷标志", direction);
        SetFlowRaw(record, "业务产品种类", summary);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "记账信息", GetPositionedCell(row, "PostingDate"));
        SetFlowRaw(record, "入账日期", GetPositionedCell(row, "PostingDate"));
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方单位", oppositeName);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "对方行号", oppositeBankNo);
        SetFlowRaw(record, "用途", usage);
        SetFlowRaw(record, "附言", remark);
        SetFlowRaw(record, "截止可用余额", GetPositionedCell(row, "AvailableBalance"));
        return true;
    }

    private static bool TryParseIcbcCorporateDebitCreditRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = GetPositionedCell(row, "Date");
        var time = GetPositionedCell(row, "Time");
        var debitText = GetPositionedCell(row, "Debit");
        var creditText = GetPositionedCell(row, "Credit");
        var balanceText = GetPositionedCell(row, "Balance");
        var direction = GetPositionedCell(row, "Direction");
        if (!Regex.IsMatch(date, @"^\d{8}$")
            || !Regex.IsMatch(time, @"^\d{2}:\d{2}:\d{2}$")
            || (string.IsNullOrWhiteSpace(debitText) && string.IsNullOrWhiteSpace(creditText)))
        {
            return false;
        }

        var ownAccount = GetPositionedCell(row, "OwnAccount");
        var summary = GetPositionedCell(row, "Summary");
        var usage = GetPositionedCell(row, "Usage");
        var oppositeName = GetPositionedCell(row, "OppositeName");
        var oppositeAccount = GetPositionedCell(row, "OppositeAccount");
        var oppositeBank = GetPositionedCell(row, "OppositeBank");
        var voucherNum = GetPositionedCell(row, "VoucherNum");

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(ownAccount, user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull($"{FormatCompactDate(date)} {time}");
        record.ProductType = summary;
        record.ProductName = summary;
        record.ProductBrief = summary;
        record.Usage = usage;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.OppositeBank = oppositeBank;
        record.VoucherNum = voucherNum;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(record, debitText, creditText, "借方发生额", "贷方发生额", direction);

        SetFlowRaw(record, "日期", $"{FormatCompactDate(date)} {time}");
        SetFlowRaw(record, "交易时间", $"{FormatCompactDate(date)} {time}");
        SetFlowRaw(record, "本方账号", ownAccount);
        SetFlowRaw(record, "借贷标志", direction);
        SetFlowRaw(record, "凭证号", voucherNum);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "用途", usage);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "对方账户开户行", oppositeBank);
        return true;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupEverbrightCorporateRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        foreach (var line in lines)
        {
            var text = CleanPdfValue(line.Text);
            if (IsEverbrightCorporateIgnoredLine(text))
            {
                continue;
            }

            if (Regex.IsMatch(text, @"^\d+\s+\d{8}\s+\d{6}\s+(?:借方|贷方)\s+[-+]?\d[\d,]*\.\d{2}\s+[-+]?\d[\d,]*\.\d{2}"))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [line];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static bool TryParseEverbrightCorporateRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (group.Count == 0)
        {
            return false;
        }

        var firstLine = CleanPdfValue(group[0].Text);
        var match = Regex.Match(
            firstLine,
            @"^(?<index>\d+)\s+(?<date>\d{8})\s+(?<time>\d{6})\s+(?<direction>借方|贷方)\s+(?<amount>[-+]?\d[\d,]*\.\d{2})\s+(?<balance>[-+]?\d[\d,]*\.\d{2})(?:\s+(?<tail>.*))?$");
        if (!match.Success)
        {
            return false;
        }

        var parts = new List<string>();
        AddEverbrightCorporatePart(parts, match.Groups["tail"].Value);
        parts.AddRange(group.Skip(1).Select(item => CleanPdfValue(item.Text)).Where(item => !string.IsNullOrWhiteSpace(item)));

        var oppositeAccountParts = new List<string>();
        while (parts.Count > 0 && TryTakeLeadingEverbrightNumber(parts[0], oppositeAccountParts.Count > 0, out var numberPart, out var remainder))
        {
            oppositeAccountParts.Add(numberPart);
            parts.RemoveAt(0);
            AddEverbrightCorporatePart(parts, remainder, insertAtStart: true);
        }

        var voucher = string.Empty;
        var summary = string.Empty;
        var serial = string.Empty;
        var oppositeName = string.Empty;
        var voucherIndex = parts.FindIndex(item => Regex.IsMatch(item, @"^\d{3}\s+.+\s+[0-9A-Za-z]{5,}$"));
        if (voucherIndex >= 0)
        {
            var voucherLine = parts[voucherIndex];
            var voucherMatch = Regex.Match(voucherLine, @"^(?<voucher>\d{3})\s+(?<summary>.+?)\s+(?<serial>[0-9A-Za-z]{5,})$");
            if (voucherMatch.Success)
            {
                voucher = voucherMatch.Groups["voucher"].Value;
                summary = voucherMatch.Groups["summary"].Value;
                serial = voucherMatch.Groups["serial"].Value;
            }

            foreach (var tail in parts.Skip(voucherIndex + 1))
            {
                if (Regex.IsMatch(tail, @"^[0-9A-Za-z]{4,}$"))
                {
                    serial += tail;
                }
                else
                {
                    summary = AppendPdfCellText(summary, tail);
                }
            }

            oppositeName = CollapseChineseSeparatedWords(string.Join(' ', parts.Take(voucherIndex)));
        }
        else
        {
            while (parts.Count > 0 && Regex.IsMatch(parts[^1], @"^[0-9A-Za-z]{4,}$"))
            {
                serial = string.Concat(parts[^1], serial);
                parts.RemoveAt(parts.Count - 1);
            }

            var summaryLineIndex = parts.FindLastIndex(item => Regex.IsMatch(item, @"^.+\s+[0-9A-Za-z]{5,}$"));
            if (summaryLineIndex >= 0)
            {
                var summaryLineMatch = Regex.Match(parts[summaryLineIndex], @"^(?<before>.+?)\s+(?<serial>[0-9A-Za-z]{5,})$");
                if (summaryLineMatch.Success)
                {
                    serial = string.Concat(summaryLineMatch.Groups["serial"].Value, serial);
                    var before = CleanPdfValue(summaryLineMatch.Groups["before"].Value);
                    var nameParts = parts.Take(summaryLineIndex).ToList();
                    if (nameParts.Count == 0)
                    {
                        var beforeTokens = SplitWords(before);
                        if (beforeTokens.Count >= 2)
                        {
                            oppositeName = beforeTokens[0];
                            summary = CollapseChineseSeparatedWords(string.Join(' ', beforeTokens.Skip(1)));
                        }
                        else
                        {
                            summary = before;
                        }
                    }
                    else
                    {
                        oppositeName = CollapseChineseSeparatedWords(string.Join(' ', nameParts));
                        summary = before;
                    }

                    parts = [];
                }
            }

            if (parts.Count > 0)
            {
                oppositeName = parts[0];
                summary = CollapseChineseSeparatedWords(string.Join(' ', parts.Skip(1)));
            }
        }

        var date = FormatCompactDate(match.Groups["date"].Value);
        var time = FormatCompactTime(match.Groups["time"].Value);
        var direction = match.Groups["direction"].Value;
        var amountText = match.Groups["amount"].Value;
        var balanceText = match.Groups["balance"].Value;
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.Remark = summary;
        record.TradeExplain = summary;
        record.VoucherNum = voucher;
        record.SerialNum = serial;
        record.LogNum = serial;
        record.OppositeAccount = CleanPdfValue(string.Concat(oppositeAccountParts));
        record.OppositeUsername = CollapseChineseSeparatedWords(oppositeName);
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(
            record,
            direction.Contains("借", StringComparison.Ordinal) ? amountText : string.Empty,
            direction.Contains("贷", StringComparison.Ordinal) ? amountText : string.Empty,
            "借方发生额",
            "贷方发生额",
            direction);

        SetFlowRaw(record, "序号", match.Groups["index"].Value);
        SetFlowRaw(record, "交易日期", date);
        SetFlowRaw(record, "时间", time);
        SetFlowRaw(record, "借/贷", direction);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方名称", record.OppositeUsername);
        SetFlowRaw(record, "凭证号", voucher);
        SetFlowRaw(record, "凭证序号", voucher);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "流水号", serial);
        SetFlowRaw(record, "交易柜员号", serial);
        return true;
    }

    private static IReadOnlyList<CcbCorporateCellRow> BuildCcbCorporateCellRows(
        PdfExtractedDocument document,
        CcbCorporateLayout layout)
    {
        var expectedColumnCount = layout == CcbCorporateLayout.PaperLedger ? 10 : 17;
        var rows = new List<CcbCorporateCellRow>();
        foreach (var pageGroup in document.TableCells
            .GroupBy(item => item.PageNumber)
            .OrderBy(group => group.Key))
        {
            var pageCells = pageGroup
                .GroupBy(item => new
                {
                    Left = Math.Round(item.Left, 1),
                    Right = Math.Round(item.Right, 1),
                    Top = Math.Round(item.Top, 1),
                    Bottom = Math.Round(item.Bottom, 1)
                })
                .Select(group => group.First())
                .ToList();
            var pageCharacters = document.Characters
                .Where(item => item.PageNumber == pageGroup.Key)
                .ToList();
            var anchors = pageCells
                .Where(item => item.Left < (layout == CcbCorporateLayout.PaperLedger ? 80d : 50d))
                .Select(item => new
                {
                    Box = item,
                    Text = ExtractCcbCorporateCellText(pageCharacters, item)
                })
                .Where(item => layout == CcbCorporateLayout.PaperLedger
                    ? Regex.IsMatch(item.Text, @"^\d{8}$")
                    : Regex.IsMatch(item.Text, @"^\d{16,}$"))
                .OrderBy(item => item.Box.Top)
                .ThenBy(item => item.Box.Left)
                .ToList();

            foreach (var anchor in anchors)
            {
                var rowBoxes = pageCells
                    .Where(item => Math.Abs(item.Top - anchor.Box.Top) <= 0.75d
                        && Math.Abs(item.Bottom - anchor.Box.Bottom) <= 0.75d)
                    .OrderBy(item => item.Left)
                    .ToList();
                if (rowBoxes.Count != expectedColumnCount)
                {
                    throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
                }

                rows.Add(new CcbCorporateCellRow(
                    pageGroup.Key,
                    anchor.Box.Top,
                    rowBoxes
                        .Select(item => ExtractCcbCorporateCellText(pageCharacters, item))
                        .ToList()));
            }
        }

        return rows;
    }

    private static string ExtractCcbCorporateCellText(
        IReadOnlyList<PdfTextWord> pageCharacters,
        PdfTableCellBox box)
    {
        var characters = pageCharacters
            .Where(item => GetHorizontalCenter(item) >= box.Left - 0.2d
                && GetHorizontalCenter(item) <= box.Right + 0.2d
                && ((item.Top + item.Bottom) / 2d) >= box.Top - 0.2d
                && ((item.Top + item.Bottom) / 2d) <= box.Bottom + 0.2d)
            .OrderBy(item => item.Top)
            .ThenBy(item => item.Left)
            .ToList();
        if (characters.Count == 0)
        {
            return string.Empty;
        }

        var lines = new List<List<PdfTextWord>>();
        foreach (var character in characters)
        {
            if (lines.Count == 0
                || Math.Abs(lines[^1].Average(item => item.Top) - character.Top) > 2.5d)
            {
                lines.Add([character]);
            }
            else
            {
                lines[^1].Add(character);
            }
        }

        return CleanPdfValue(string.Concat(lines
            .SelectMany(line => line.OrderBy(item => item.Left))
            .Select(item => item.Text)));
    }

    private static bool TryParseCcbCorporatePaperLedgerRecord(
        CcbCorporateCellRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (row.Cells.Count != 10)
        {
            return false;
        }

        var dateText = row.Cells[0];
        var debitText = row.Cells[5];
        var creditText = row.Cells[6];
        var balanceText = row.Cells[8];
        if (!Regex.IsMatch(dateText, @"^\d{8}$")
            || ParseDateTimeOrNull(dateText) is not { } accountTime
            || ParseDoubleOrNull(debitText) is null
            || ParseDoubleOrNull(creditText) is null
            || ParseDoubleOrNull(balanceText) is not { } balance)
        {
            return false;
        }

        var voucherType = row.Cells[1];
        var voucherNum = row.Cells[2];
        var summary = row.Cells[3];
        var oppositeName = row.Cells[4];
        var direction = row.Cells[7];
        var serial = NormalizeCcbTransactionSerialValue(row.Cells[9]);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = user.AccountNo;
        record.AccountTime = accountTime;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.ProductType = summary;
        record.OppositeUsername = oppositeName;
        record.VoucherType = voucherType;
        record.VoucherNum = voucherNum;
        record.SerialNum = serial;
        record.LogNum = serial;
        record.SequenceNum = serial;
        record.Currency = NormalizeCurrencyText(FirstNotBlank(user.Currency, "人民币"));
        record.CreditType = direction;
        record.Balance = balance;
        record.BalanceAmount = balance;
        ApplyCorporateDebitCredit(record, debitText, creditText, "借方", "贷方");

        SetFlowRaw(record, "日期", dateText);
        SetFlowRaw(record, "凭证种类", voucherType);
        SetFlowRaw(record, "凭证号码", voucherNum);
        SetFlowRaw(record, "凭证号", voucherNum);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "借贷", direction);
        SetFlowRaw(record, "交易", direction);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "交易流水号", serial);
        return true;
    }

    private static bool TryParseCcbCorporateAccountDetailRecord(
        CcbCorporateCellRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (row.Cells.Count != 17)
        {
            return false;
        }

        var account = row.Cells[0];
        var dateTime = NormalizeCompactDateTimeCell(row.Cells[1]);
        var debitText = row.Cells[2];
        var creditText = row.Cells[3];
        var balanceText = row.Cells[4];
        if (string.IsNullOrWhiteSpace(account)
            || !Regex.IsMatch(dateTime, @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}$")
            || ParseDateTimeOrNull(dateTime) is not { } accountTime
            || ParseDoubleOrNull(debitText) is null
            || ParseDoubleOrNull(creditText) is null
            || ParseDoubleOrNull(balanceText) is not { } balance)
        {
            return false;
        }

        var summary = row.Cells[10];
        var remark = row.Cells[11];
        var compositeSerial = row.Cells[12];
        var (detailNumber, transactionSerial) = SplitCcbCorporateSerial(compositeSerial);
        var voucherType = row.Cells[14];
        var voucherNum = row.Cells[15];
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = account;
        record.AccountTime = accountTime;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.ProductType = summary;
        record.Remark = remark;
        record.SerialNum = transactionSerial;
        record.LogNum = transactionSerial;
        record.SequenceNum = string.Empty;
        record.VoucherType = voucherType;
        record.VoucherNum = voucherNum;
        record.Currency = NormalizeCurrencyText(FirstNotBlank(row.Cells[5], user.Currency, "人民币"));
        record.OppositeUsername = row.Cells[6];
        record.OppositeAccount = row.Cells[7];
        record.OppositeBank = row.Cells[8];
        record.TradeChannel = row.Cells[16];
        record.Balance = balance;
        record.BalanceAmount = balance;
        ApplyCcbCorporateAccountDetailDebitCredit(record, debitText, creditText);

        SetFlowRaw(record, "日期", dateTime);
        SetFlowRaw(record, "交易时间", dateTime);
        SetFlowRaw(record, "记账日期", row.Cells[9]);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "备注", remark);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "交易流水号", transactionSerial);
        SetFlowRaw(record, "账户明细编号", detailNumber);
        SetFlowRaw(record, "账户明细编号-交易流水号", compositeSerial);
        SetFlowRaw(record, "企业流水号", row.Cells[13]);
        SetFlowRaw(record, "凭证种类", voucherType);
        SetFlowRaw(record, "凭证号码", voucherNum);
        SetFlowRaw(record, "凭证号", voucherNum);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方行名", record.OppositeBank);
        SetFlowRaw(record, "对方开户机构", record.OppositeBank);
        SetFlowRaw(record, "交易渠道", record.TradeChannel);
        SetFlowRaw(record, "交易介质编号", record.TradeChannel);
        return true;
    }

    private static double? ApplyCcbCorporateAccountDetailDebitCredit(
        FlowRecord record,
        string debitText,
        string creditText)
    {
        var debit = ParseDoubleOrNull(debitText);
        var credit = ParseDoubleOrNull(creditText);
        var signedAmount = debit.HasValue && credit.HasValue
            ? credit.Value - debit.Value
            : (double?)null;
        if (signedAmount.HasValue && Math.Abs(signedAmount.Value) <= 0.005d)
        {
            signedAmount = null;
        }

        record.TradeMoney = signedAmount;
        ApplySignedAmountColumns(record, signedAmount);
        SetFlowRaw(record, "借方", debitText);
        SetFlowRaw(record, "贷方", creditText);
        return signedAmount;
    }

    private static (string DetailNumber, string TransactionSerial) SplitCcbCorporateSerial(string value)
    {
        var composite = CleanPdfValue(value);
        var separatorIndex = composite.IndexOf('-');
        if (separatorIndex < 0)
        {
            return (string.Empty, NormalizeCcbTransactionSerialValue(composite));
        }

        return (
            CleanPdfValue(composite[..separatorIndex]),
            NormalizeCcbTransactionSerialValue(composite[(separatorIndex + 1)..]));
    }

    private static string NormalizeCcbTransactionSerialValue(string value)
    {
        var serial = CleanPdfValue(value);
        return serial.Equals("null", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : serial;
    }

    private static void ApplyCcbCorporateOpeningBalance(
        BankUser user,
        Bank bank,
        IReadOnlyList<FlowRecord> records)
    {
        if (user.OpeningBalance != 0
            || records.FirstOrDefault() is not { Balance: { } balance, TradeMoney: { } amount })
        {
            return;
        }

        var openingBalance = Math.Round(balance - amount, 2, MidpointRounding.AwayFromZero);
        user.OpeningBalance = (decimal)openingBalance;
        SetUserNamed(user, bank, "期初余额", openingBalance.ToString("0.00", CultureInfo.InvariantCulture));
    }

    private static void ValidateCcbCorporateAccountDetailBalances(IReadOnlyList<FlowRecord> records)
    {
        if (records.FirstOrDefault() is not { Balance: { } firstBalance } firstRecord)
        {
            throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
        }

        // Validate against the statement itself rather than a pre-existing user's
        // saved opening balance, which may belong to a different import period.
        var previousBalance = firstBalance - (firstRecord.TradeMoney ?? 0d);
        foreach (var record in records)
        {
            if (!record.Balance.HasValue)
            {
                throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
            }

            var balanceChange = Math.Round(
                record.Balance.Value - previousBalance,
                2,
                MidpointRounding.AwayFromZero);
            var signedAmount = Math.Round(
                record.TradeMoney ?? 0d,
                2,
                MidpointRounding.AwayFromZero);
            if (Math.Abs(balanceChange - signedAmount) > 0.015d)
            {
                throw new InvalidDataException(CreateUnsupportedCcbCorporateLayoutMessage());
            }

            previousBalance = record.Balance.Value;
        }
    }

    private static bool TryParseBocomCorporateRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var index = GetPositionedCell(row, "Index");
        var accountingDate = FormatCompactDate(GetPositionedCell(row, "AccountingDate"));
        var tradeDate = FormatCompactDate(GetPositionedCell(row, "TradeDate"));
        var debitText = GetPositionedCell(row, "Debit");
        var creditText = GetPositionedCell(row, "Credit");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(index, @"^\d+$")
            || !Regex.IsMatch(tradeDate, @"^\d{4}-\d{2}-\d{2}$")
            || (string.IsNullOrWhiteSpace(debitText) && string.IsNullOrWhiteSpace(creditText)))
        {
            return false;
        }

        var tradeName = GetPositionedCell(row, "TradeName")
            .Replace("二代支付来账自动入账", "二代支付来账-自动入账", StringComparison.Ordinal);
        var summary = GetPositionedCell(row, "Summary");
        var serial = GetPositionedCell(row, "Serial");
        var serialToken = Regex.Match(serial, @"[A-Za-z]{3}[A-Za-z0-9]+", RegexOptions.CultureInvariant);
        if (serialToken.Success)
        {
            var spill = string.Concat(serial.AsSpan(0, serialToken.Index), serial.AsSpan(serialToken.Index + serialToken.Length));
            summary = string.Concat(summary, spill);
            serial = serialToken.Value;
        }
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(tradeDate);
        record.ProductName = tradeName;
        record.ProductBrief = FirstNotBlank(summary, tradeName);
        record.ProductType = tradeName;
        record.VoucherType = GetPositionedCell(row, "VoucherType");
        record.VoucherNum = GetPositionedCell(row, "VoucherNum");
        record.SerialNum = serial;
        record.LogNum = serial;
        record.OppositeAccount = GetPositionedCell(row, "OppositeAccount");
        record.OppositeUsername = GetPositionedCell(row, "OppositeName");
        record.OppositeBank = GetPositionedCell(row, "OppositeBank");
        record.AccountNum = GetPositionedCell(row, "CardNo");
        record.TradePlace = GetPositionedCell(row, "TradePlace");
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(record, debitText, creditText, "借方", "贷方");

        SetFlowRaw(record, "序号", index);
        SetFlowRaw(record, "日期", tradeDate);
        SetFlowRaw(record, "会计日期", accountingDate);
        SetFlowRaw(record, "交易日期", tradeDate);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "凭证种类", record.VoucherType);
        SetFlowRaw(record, "凭证号码", record.VoucherNum);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "流水号", serial);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "交易名称", tradeName);
        SetFlowRaw(record, "卡号", record.AccountNum);
        SetFlowRaw(record, "交易地点", record.TradePlace);
        SetFlowRaw(record, "对方行名", record.OppositeBank);
        return true;
    }

    private static bool TryParseCmbcCorporateRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var dateTime = NormalizeSlashDateTimeCell(GetPositionedCell(row, "DateTime"));
        var debitText = GetPositionedCell(row, "Debit");
        var creditText = GetPositionedCell(row, "Credit");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(dateTime, @"^\d{4}/\d{2}/\d{2}\s+\d{2}:\d{2}:\d{2}$")
            || (string.IsNullOrWhiteSpace(debitText) && string.IsNullOrWhiteSpace(creditText)))
        {
            return false;
        }

        var counterparty = GetPositionedCell(row, "Counterparty");
        var (oppositeName, oppositeAccount) = SplitCounterpartyNameAndAccount(counterparty);
        var summary = GetPositionedCell(row, "Summary");
        var serial = GetPositionedCell(row, "Serial");
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(dateTime);
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.ProductType = summary;
        record.VoucherType = GetPositionedCell(row, "VoucherType");
        record.VoucherNum = GetPositionedCell(row, "VoucherNum");
        record.SerialNum = serial;
        record.LogNum = serial;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.OppositeBank = GetPositionedCell(row, "OppositeBank");
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(record, debitText, creditText, "借方发生额", "贷方发生额");

        SetFlowRaw(record, "交易日期", dateTime);
        SetFlowRaw(record, "交易时间", dateTime);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "凭证类型", record.VoucherType);
        SetFlowRaw(record, "凭证号码", record.VoucherNum);
        SetFlowRaw(record, "交易金额", FormatMoney(Math.Abs(record.TradeMoney ?? 0)));
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "流水号", serial);
        SetFlowRaw(record, "对方帐号", oppositeAccount);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方户名/账号", counterparty);
        SetFlowRaw(record, "对方行名", record.OppositeBank);
        return true;
    }

    private static bool TryParseAbcCorporateRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var dateTime = NormalizeDashDateTimeCell(GetPositionedCell(row, "DateTime"));
        var incomeText = GetPositionedCell(row, "Income");
        var expenseText = GetPositionedCell(row, "Expense");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(dateTime, @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}$")
            || (string.IsNullOrWhiteSpace(incomeText) && string.IsNullOrWhiteSpace(expenseText)))
        {
            return false;
        }

        var summary = GetPositionedCell(row, "Summary");
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(dateTime);
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.ProductType = summary;
        record.Remark = summary;
        record.TradeExplain = summary;
        record.OppositeAccount = GetPositionedCell(row, "OppositeAccount");
        record.OppositeUsername = GetPositionedCell(row, "OppositeName");
        record.OppositeBank = GetPositionedCell(row, "OppositeBank");
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(record, expenseText, incomeText, "支出金额", "收入金额");

        SetFlowRaw(record, "日期", dateTime);
        SetFlowRaw(record, "交易时间", dateTime);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "交易金额", FormatMoney(Math.Abs(record.TradeMoney ?? 0)));
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "附言", summary);
        SetFlowRaw(record, "对方名称", record.OppositeUsername);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "交易对手账号", record.OppositeAccount);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方开户行", record.OppositeBank);
        return true;
    }

    private static IReadOnlyList<PdfPositionedRow> BuildPositionedRowsWithTopLead(
        IReadOnlyList<PdfTextWord> words,
        IReadOnlyList<PdfPositionedColumnSpec> columns,
        Func<PdfTextWord, bool> isHeaderWord,
        Func<string, bool> isFooterWord,
        string rowStartPattern,
        double rowStartLeftMax,
        double defaultHeaderBottom,
        double rowTopLead,
        Func<PdfTextWord, IReadOnlyList<PdfTextWord>, bool>? isRowStartWord = null,
        Func<IEnumerable<PdfTextWord>, string>? joinCellWords = null,
        Func<string, string>? cleanWordText = null,
        double? minimumRowStartGap = null)
    {
        if (words.Count == 0)
        {
            return [];
        }

        var rows = new List<PdfPositionedRow>();
        foreach (var pageGroup in words.GroupBy(item => item.PageNumber).OrderBy(group => group.Key))
        {
            var pageWords = pageGroup
                .Select(item => item with { Text = (cleanWordText ?? CleanPdfValue)(item.Text) })
                .Where(item => !string.IsNullOrWhiteSpace(item.Text))
                .OrderBy(item => item.Top)
                .ThenBy(item => item.Left)
                .ToList();

            var headerBottom = Math.Max(
                defaultHeaderBottom,
                pageWords
                    .Where(isHeaderWord)
                    .Select(item => item.Bottom)
                    .DefaultIfEmpty(defaultHeaderBottom)
                    .Max()) + 0.5;
            var footerTop = pageWords
                .Where(item => item.Top > headerBottom && isFooterWord(item.Text))
                .Select(item => item.Top)
                .DefaultIfEmpty(double.MaxValue)
                .Min();
            var rowStartWords = pageWords
                .Where(item => item.Top > headerBottom
                    && item.Top < footerTop
                    && item.Left < rowStartLeftMax
                    && (isRowStartWord?.Invoke(item, pageWords) ?? Regex.IsMatch(item.Text, rowStartPattern)))
                .OrderBy(item => item.Top)
                .ThenBy(item => item.Left)
                .ToList();
            var minimumStartGap = minimumRowStartGap ?? Math.Max(6d, rowTopLead * 1.5d);
            rowStartWords = rowStartWords
                .Aggregate(new List<PdfTextWord>(), (items, word) =>
                {
                    if (items.Count == 0 || word.Top - items[^1].Top >= minimumStartGap)
                    {
                        items.Add(word);
                    }

                    return items;
                });

            for (var index = 0; index < rowStartWords.Count; index++)
            {
                var currentStart = rowStartWords[index];
                var bandTop = Math.Max(headerBottom, currentStart.Top - rowTopLead);
                var bandBottom = index + 1 < rowStartWords.Count
                    ? Math.Max(currentStart.Top, rowStartWords[index + 1].Top - rowTopLead)
                    : footerTop;

                var rowWords = pageWords
                    .Where(item => item.Top >= bandTop && item.Top < bandBottom)
                    .OrderBy(item => item.Top)
                    .ThenBy(item => item.Left)
                    .ToList();
                var cells = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var column in columns)
                {
                    var columnWords = rowWords
                        .Where(item => GetHorizontalCenter(item) >= column.Left && GetHorizontalCenter(item) < column.Right)
                        .ToList();
                    var value = joinCellWords?.Invoke(columnWords) ?? JoinPositionedCellWords(columnWords);
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        cells[column.Key] = value;
                    }
                }

                rows.Add(new PdfPositionedRow(pageGroup.Key, currentStart.Top, cells));
            }
        }

        return rows;
    }

    private static bool IsIcbcCorporateHeaderWord(PdfTextWord word)
    {
        return word.Text is "对方账号" or "交易时间" or "借贷标志" or "对方单位" or "对方行号" or "用途" or "摘要" or "附言" or "余额" or "发生额" or "入账日期" or "可用额度";
    }

    private static bool IsIcbcCorporateDebitCreditHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易时间" or "本方账号" or "对方户名" or "对方账号" or "对方账户开户行"
            or "凭证号" or "借/贷" or "借方发生额" or "贷方发生额" or "摘要" or "用途" or "余额";
    }

    private static bool IsIcbcCorporateFooterWord(string text)
    {
        return text.StartsWith("重要提示", StringComparison.Ordinal)
            || text.StartsWith("若与实际交易不符", StringComparison.Ordinal)
            || text.StartsWith("第", StringComparison.Ordinal);
    }

    private static bool IsEverbrightCorporateIgnoredLine(string text)
    {
        var value = CleanPdfValue(text);
        return IsCommonIgnoredLine(value)
            || value.Contains("中国光大银行对公账户对账单", StringComparison.Ordinal)
            || value.StartsWith("查询日期：", StringComparison.Ordinal)
            || value.StartsWith("账号：", StringComparison.Ordinal)
            || value.StartsWith("借方发生额：", StringComparison.Ordinal)
            || value.StartsWith("借方笔数：", StringComparison.Ordinal)
            || value.StartsWith("银行盖章", StringComparison.Ordinal)
            || value.StartsWith("序号 交易日期", StringComparison.Ordinal)
            || value.StartsWith("第", StringComparison.Ordinal);
    }

    private static bool IsBocomCorporateHeaderWord(PdfTextWord word)
    {
        return word.Text is "序号" or "会计日期" or "交易日期" or "交易名称" or "凭证种类" or "凭证号码" or "借方发生额" or "贷方发生额" or "余额" or "卡号" or "交易地点" or "对方账号" or "对方户名" or "对方行名" or "摘要" or "流水号";
    }

    private static bool IsBocomCorporateFooterWord(string text)
    {
        return text.StartsWith("当前账单", StringComparison.Ordinal)
            || text.StartsWith("本页累计", StringComparison.Ordinal)
            || text.StartsWith("本月累计", StringComparison.Ordinal)
            || text.StartsWith("出单截止日期", StringComparison.Ordinal)
            || text.StartsWith("本月第", StringComparison.Ordinal)
            || text.StartsWith("第", StringComparison.Ordinal)
            || text.StartsWith("交通银行重庆市分行", StringComparison.Ordinal);
    }

    private static IReadOnlyList<PdfTextWord> BuildBocomCorporatePositionedWords(PdfExtractedDocument document)
    {
        var positioned = document.Words
            .Where(word => word.Top <= 130
                || IsBocomCorporateFooterWord(CleanPdfValue(word.Text))
                || GetHorizontalCenter(word) < 516
                || GetHorizontalCenter(word) >= 832)
            .Select(word => word with { Text = CleanPdfValue(word.Text) })
            .ToList();
        positioned.AddRange(document.Characters
            .Where(character => character.Top > 130
                && GetHorizontalCenter(character) >= 516
                && GetHorizontalCenter(character) < 832
                && !char.IsWhiteSpace(character.Text.FirstOrDefault())));
        return positioned;
    }

    private static string JoinBocomCorporateCharacterWords(IEnumerable<PdfTextWord> words)
    {
        var remaining = words.OrderBy(word => word.Top).ThenBy(word => word.Left).ToList();
        var lines = new List<List<PdfTextWord>>();
        foreach (var word in remaining)
        {
            var line = lines.LastOrDefault(items => Math.Abs(items[0].Top - word.Top) <= 2.5);
            if (line is null)
            {
                lines.Add([word]);
            }
            else
            {
                line.Add(word);
            }
        }

        return CleanPdfValue(string.Concat(lines.SelectMany(line => line.OrderBy(word => word.Left)).Select(word => word.Text)));
    }

    private static bool IsCmbcCorporateHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易时间" or "摘要" or "凭证类型" or "凭证号码" or "借方发生额" or "贷方发生额" or "账户余额" or "流水号" or "对方户名/账号" or "对方行名";
    }

    private static bool IsCmbcCorporateFooterWord(string text)
    {
        return text.StartsWith("打印渠道:", StringComparison.Ordinal)
            || text.StartsWith("打印渠道：", StringComparison.Ordinal)
            || text.StartsWith("单位账户对账单", StringComparison.Ordinal)
            || text.StartsWith("客户名称:", StringComparison.Ordinal)
            || text.StartsWith("开户机构:", StringComparison.Ordinal)
            || text.StartsWith("借方发生", StringComparison.Ordinal)
            || text.StartsWith("贷方发生", StringComparison.Ordinal)
            || text.StartsWith("合计笔数:", StringComparison.Ordinal)
            || text.StartsWith("期末余额:", StringComparison.Ordinal)
            || text.StartsWith("第", StringComparison.Ordinal)
            || text.StartsWith("__", StringComparison.Ordinal);
    }

    private static bool IsAbcCorporateHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易时间" or "收入金额" or "支出金额" or "账户余额" or "对方账号" or "对方户名" or "对方开户行" or "摘要";
    }

    private static bool IsAbcCorporateFooterWord(string text)
    {
        return text.StartsWith("第", StringComparison.Ordinal)
            || text.Contains("账户明细", StringComparison.Ordinal)
            || text.StartsWith("账号:", StringComparison.Ordinal);
    }

    private static void AddEverbrightCorporatePart(IList<string> parts, string value, bool insertAtStart = false)
    {
        var cleaned = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return;
        }

        if (insertAtStart)
        {
            parts.Insert(0, cleaned);
        }
        else
        {
            parts.Add(cleaned);
        }
    }

    private static bool TryTakeLeadingEverbrightNumber(string value, bool allowShortContinuation, out string numberPart, out string remainder)
    {
        numberPart = string.Empty;
        remainder = string.Empty;
        var text = CleanPdfValue(value);
        var match = Regex.Match(text, @"^(?<number>\d+)(?:\s+(?<rest>.*))?$");
        if (!match.Success)
        {
            return false;
        }

        if (match.Groups["number"].Value.Length < 3 && !allowShortContinuation)
        {
            return false;
        }

        numberPart = match.Groups["number"].Value;
        remainder = match.Groups["rest"].Value;
        return true;
    }

    private static string FormatCompactTime(string value)
    {
        var digits = Regex.Replace(CleanPdfValue(value), @"\D", string.Empty);
        return digits.Length >= 6
            ? $"{digits[..2]}:{digits.Substring(2, 2)}:{digits.Substring(4, 2)}"
            : CleanPdfValue(value);
    }

    private static string NormalizeCompactDateTimeCell(string value)
    {
        var text = CleanPdfValue(value);
        var digits = Regex.Replace(text, @"[^\d]", string.Empty);
        if (digits.Length < 14)
        {
            return text;
        }

        return $"{FormatCompactDate(digits[..8])} {FormatCompactTime(digits.Substring(8, 6))}";
    }

    private static string NormalizeSlashDateTimeCell(string value)
    {
        var text = CleanPdfValue(value);
        var match = Regex.Match(text, @"(?<date>\d{4}/\d{2}/\d{2})(?<time>\d{2}:\d{2}:\d{2})");
        return match.Success ? $"{match.Groups["date"].Value} {match.Groups["time"].Value}" : text;
    }

    private static string NormalizeDashDateTimeCell(string value)
    {
        var text = CleanPdfValue(value);
        var match = Regex.Match(text, @"(?<date>\d{4}-\d{2}-\d{2})(?<time>\d{2}:\d{2}:\d{2})");
        return match.Success ? $"{match.Groups["date"].Value} {match.Groups["time"].Value}" : text;
    }

    private static string NormalizeChineseDate(string value)
    {
        var text = CleanPdfValue(value);
        return DateTime.TryParseExact(text, "yyyy年MM月dd日", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : text;
    }

    private static (string Name, string Account) SplitCounterpartyNameAndAccount(string value)
    {
        var text = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty);
        }

        var separatorIndex = text.LastIndexOf('/');
        if (separatorIndex >= 0)
        {
            return (
                CollapseChineseSeparatedWords(text[..separatorIndex]),
                CleanPdfValue(text[(separatorIndex + 1)..]));
        }

        var accountMatch = Regex.Match(text, @"(?<account>\d{8,})$");
        if (accountMatch.Success)
        {
            var account = accountMatch.Groups["account"].Value;
            return (
                CollapseChineseSeparatedWords(text[..^account.Length]),
                account);
        }

        return (CollapseChineseSeparatedWords(text), string.Empty);
    }

    private static bool TryParseSpdbCorporateRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = GetPositionedCell(row, "Date");
        var debitText = GetPositionedCell(row, "Debit");
        var creditText = GetPositionedCell(row, "Credit");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(date, @"^\d{4}/\d{2}/\d{2}$"))
        {
            return false;
        }

        var serial = GetPositionedCell(row, "Serial");
        var summary = StripSpdbCorporatePositionedArtifacts(GetPositionedCell(row, "Summary"));
        var remark = StripSpdbCorporatePositionedArtifacts(GetPositionedCell(row, "Remark"));
        var oppositeBank = StripSpdbCorporatePositionedArtifacts(GetPositionedCell(row, "OppositeBank"));
        var oppositeName = StripSpdbCorporatePositionedArtifacts(GetPositionedCell(row, "OppositeName"));
        var fallbackAmountText = string.Empty;
        if (string.IsNullOrWhiteSpace(debitText) && string.IsNullOrWhiteSpace(creditText))
        {
            fallbackAmountText = ExtractSpdbCorporateFallbackAmount(
                ref summary,
                ref remark,
                ref oppositeName,
                ref oppositeBank);
            if (string.IsNullOrWhiteSpace(fallbackAmountText))
            {
                return false;
            }
        }

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.SerialNum = serial;
        record.LogNum = serial;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.Remark = remark;
        record.OppositeUsername = oppositeName;
        record.OppositeBank = oppositeBank;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        var signedAmount = ApplyCorporateDebitCredit(record, debitText, creditText, "借方", "贷方");
        if (!signedAmount.HasValue)
        {
            record.TradeMoney = ParseDoubleOrNull(fallbackAmountText);
        }

        SetFlowRaw(record, "日期", date);
        SetFlowRaw(record, "柜员流水", serial);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "交易金额", fallbackAmountText);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对手机构", oppositeBank);
        SetFlowRaw(record, "对方开户行", oppositeBank);
        SetFlowRaw(record, "备注", remark);
        SetFlowRaw(record, "业务产品种类", summary);
        return true;
    }

    private static void NormalizeBocomCorporateWrappedCells(IReadOnlyList<FlowRecord> records)
    {
        for (var index = 0; index < records.Count; index++)
        {
            var current = records[index];
            if (current.OppositeUsername.StartsWith("份有限公司", StringComparison.Ordinal))
            {
                var sameRowCarry = Regex.Match(
                    current.OppositeBank,
                    @"^(?<carry>.+股)(?<bank>[\p{IsCJKUnifiedIdeographs}]{2,12}银行.*)$");
                if (sameRowCarry.Success)
                {
                    current.OppositeUsername = string.Concat(sameRowCarry.Groups["carry"].Value, current.OppositeUsername);
                    current.OppositeBank = sameRowCarry.Groups["bank"].Value;
                }
            }

            if (index == 0 || !current.OppositeUsername.StartsWith("份有限公司", StringComparison.Ordinal))
            {
                UpdateBocomCorporateCounterpartyRaw(current);
                continue;
            }

            var previous = records[index - 1];
            var nameCarry = Regex.Match(
                previous.OppositeUsername,
                @"^(?<name>.*(?:经营部|有限公司|公司|商行|中心|门市|门店|店))(?<carry>.+股)$");
            if (nameCarry.Success)
            {
                previous.OppositeUsername = nameCarry.Groups["name"].Value;
                current.OppositeUsername = string.Concat(nameCarry.Groups["carry"].Value, current.OppositeUsername);
                UpdateBocomCorporateCounterpartyRaw(previous);
            }

            UpdateBocomCorporateCounterpartyRaw(current);
        }
    }

    private static void UpdateBocomCorporateCounterpartyRaw(FlowRecord record)
    {
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方行名", record.OppositeBank);
    }

    private static void StripSpdbCorporatePositionedArtifacts(FlowRecord record)
    {
        record.ProductBrief = StripSpdbCorporatePositionedArtifacts(record.ProductBrief);
        record.ProductName = StripSpdbCorporatePositionedArtifacts(record.ProductName);
        record.Remark = StripSpdbCorporatePositionedArtifacts(record.Remark);
        record.OppositeUsername = StripSpdbCorporatePositionedArtifacts(record.OppositeUsername);
        record.OppositeBank = StripSpdbCorporatePositionedArtifacts(record.OppositeBank);

        foreach (var field in record.ExtraFields.Keys.ToArray())
        {
            record[field] = StripSpdbCorporatePositionedArtifacts(record[field]);
        }
    }

    private static void NormalizeSpdbCorporateRefundRecord(FlowRecord record)
    {
        const string refundSummaryPrefix = "\u6c47\u51fa\u9000";
        var combinedName = CleanPdfValue(record.OppositeUsername);
        var summaryStart = combinedName.IndexOf(refundSummaryPrefix, StringComparison.Ordinal);
        if (summaryStart <= 0)
        {
            return;
        }

        var detailStart = new[]
            {
                "\u9000\u6c47\u6765\u8d26",
                "\u539f\u4e1a\u52a1\u7f16\u53f7"
            }
            .Select(prefix => combinedName.IndexOf(prefix, summaryStart + refundSummaryPrefix.Length, StringComparison.Ordinal))
            .Where(index => index > summaryStart)
            .DefaultIfEmpty(-1)
            .Min();
        if (detailStart <= summaryStart)
        {
            return;
        }

        var counterpartyName = CleanPdfValue(combinedName[..summaryStart]);
        var summary = CleanPdfValue(combinedName[summaryStart..detailStart]);
        var remark = CleanPdfValue(combinedName[detailStart..]);
        var residualSummary = CleanPdfValue(record.ProductBrief);
        if (!string.IsNullOrWhiteSpace(residualSummary)
            && !residualSummary.StartsWith(refundSummaryPrefix, StringComparison.Ordinal))
        {
            remark = string.Concat(remark, residualSummary);
        }

        if (string.IsNullOrWhiteSpace(counterpartyName)
            || string.IsNullOrWhiteSpace(summary)
            || string.IsNullOrWhiteSpace(remark))
        {
            return;
        }

        record.OppositeUsername = counterpartyName;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.Remark = remark;
        SetFlowRaw(record, "\u5bf9\u65b9\u6237\u540d", counterpartyName);
        SetFlowRaw(record, "\u6458\u8981", summary);
        SetFlowRaw(record, "\u5907\u6ce8", remark);
        SetFlowRaw(record, "\u4e1a\u52a1\u4ea7\u54c1\u79cd\u7c7b", summary);
    }

    private static string StripSpdbCorporatePositionedArtifacts(string value)
    {
        var cleaned = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return string.Empty;
        }

        // The SPDB corporate statement prints its page signature beside the last table row.
        // Pdf text extraction can place that signature and the repeated English header in table cells.
        cleaned = Regex.Replace(cleaned, @"2\s*U35CJLE\s*[A-Za-z0-9]*", string.Empty, RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"Teller'?s\s*Serial\s*Number", string.Empty, RegexOptions.IgnoreCase);
        cleaned = cleaned
            .Replace("\u501f\u65b9", string.Empty, StringComparison.Ordinal)
            .Replace("Debit", string.Empty, StringComparison.OrdinalIgnoreCase);

        return CleanPdfValue(cleaned);
    }

    private static bool TryParseSpdbCorporateTextRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        double? previousBalance,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (group.Count == 0)
        {
            return false;
        }

        var firstLine = CleanPdfValue(group[0].Text);
        var startMatch = Regex.Match(firstLine, @"^(?<date>\d{4}/\d{2}/\d{2})\s+(?<serial>[0-9A-Za-z]+)\s+(?<balance>[+\-−]?\d[\d,]*\.\d{2})(?:\s+(?<tail>.*))?$");
        if (!startMatch.Success)
        {
            return false;
        }

        var detailText = CleanPdfValue(string.Join(' ', new[] { startMatch.Groups["tail"].Value }
            .Concat(group.Skip(1).Select(item => item.Text))));
        var balanceText = startMatch.Groups["balance"].Value.Replace('−', '-');
        var balance = ParseDoubleOrNull(balanceText);
        var amountText = SelectSpdbCorporateAmountText(detailText, previousBalance, balance);
        if (string.IsNullOrWhiteSpace(amountText))
        {
            return false;
        }

        var detailWithoutAmount = RemoveLastMoneyToken(detailText, amountText);
        var (oppositeBank, oppositeName, summary, remark) = SplitSpdbCorporateTextDetail(detailWithoutAmount);
        var date = startMatch.Groups["date"].Value;
        var serial = startMatch.Groups["serial"].Value;
        var amount = ParseDoubleOrNull(amountText);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.SerialNum = serial;
        record.LogNum = serial;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.Remark = remark;
        record.OppositeUsername = oppositeName;
        record.OppositeBank = oppositeBank;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.TradeMoney = amount.HasValue ? Math.Abs(amount.Value) : null;
        record.Balance = balance;
        record.BalanceAmount = record.Balance;

        SetFlowRaw(record, "日期", date);
        SetFlowRaw(record, "柜员流水", serial);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对手机构", oppositeBank);
        SetFlowRaw(record, "对方开户行", oppositeBank);
        SetFlowRaw(record, "备注", remark);
        SetFlowRaw(record, "业务产品种类", summary);
        return true;
    }

    private static bool IsSpdbCorporateTextRecordStart(string text)
    {
        return Regex.IsMatch(CleanPdfValue(text), @"^\d{4}/\d{2}/\d{2}\s+[0-9A-Za-z]+\s+[+\-−]?\d[\d,]*\.\d{2}");
    }

    private static bool IsSpdbCorporateTextIgnoredLine(string text)
    {
        var value = CleanPdfValue(text);
        return IsCommonIgnoredLine(value)
            || value.Contains("上海浦东发展银行电子对账单", StringComparison.Ordinal)
            || value.Contains("Shanghai Pudong Development Bank", StringComparison.Ordinal)
            || value.StartsWith("账单统计日期", StringComparison.Ordinal)
            || value.StartsWith("客户名称", StringComparison.Ordinal)
            || value.Contains("账户名称 Account Name", StringComparison.Ordinal)
            || value.StartsWith("账号 Account Number", StringComparison.Ordinal)
            || value.StartsWith("客户号 Customer Number", StringComparison.Ordinal)
            || value.StartsWith("账单币种", StringComparison.Ordinal)
            || value.StartsWith("金额单位", StringComparison.Ordinal)
            || value.StartsWith("第", StringComparison.Ordinal)
            || value.StartsWith("Page", StringComparison.Ordinal)
            || value.StartsWith("期末余额", StringComparison.Ordinal)
            || value.StartsWith("Ending Balance", StringComparison.Ordinal)
            || Regex.IsMatch(value, @"^\d{4}/\d{2}/\d{2}$")
            || value.Contains("Remarks:", StringComparison.Ordinal)
            || value.Contains("To ensure", StringComparison.Ordinal)
            || value.Contains("funds,please", StringComparison.OrdinalIgnoreCase)
            || value.Contains("transaction date", StringComparison.OrdinalIgnoreCase)
            || value.Contains("recorded by the bank", StringComparison.OrdinalIgnoreCase)
            || value.Contains("There is a possibility", StringComparison.Ordinal)
            || value.Contains("reconciliation for daily", StringComparison.OrdinalIgnoreCase)
            || value.Contains("actual payment", StringComparison.OrdinalIgnoreCase)
            || value.Contains("query interval", StringComparison.OrdinalIgnoreCase)
            || value.Contains("transaction details within", StringComparison.OrdinalIgnoreCase)
            || value.Contains("years can be queried", StringComparison.OrdinalIgnoreCase)
            || value.Contains("95528", StringComparison.Ordinal)
            || value.Contains("SPDB Enterprise", StringComparison.Ordinal)
            || value.Contains("Statement Generation Date", StringComparison.Ordinal)
            || value.Contains("http://cor.spdb", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("2U35CJLE", StringComparison.Ordinal)
            || value.StartsWith("汇总", StringComparison.Ordinal)
            || value.StartsWith("The Total", StringComparison.Ordinal)
            || value.StartsWith("Total number", StringComparison.Ordinal)
            || value is "交易日期" or "Transaction" or "Date" or "交易流水号" or "Serial Number" or "借方" or "Debit" or "发生额" or "Transaction Amount" or "贷方" or "Credit" or "账户余额" or "Account Balance" or "交易对手信息" or "Counterparty Information" or "对手机构" or "Counterparty" or "Institution" or "对手名称" or "Counterparty Name" or "摘要代码" or "Abstract Code" or "备注" or "Description";
    }

    private static (string OppositeBank, string OppositeName, string Summary, string Remark) SplitSpdbCorporateTextDetail(string detail)
    {
        var text = CleanPdfValue(detail);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty, string.Empty, string.Empty);
        }

        var summaryCandidates = new[]
        {
            "跨行转账(手机同城)",
            "电子渠道转账",
            "互联汇出",
            "互联汇入",
            "缴税"
        };
        var summaryIndex = -1;
        var summary = string.Empty;
        foreach (var candidate in summaryCandidates)
        {
            var index = text.LastIndexOf(candidate, StringComparison.Ordinal);
            if (index > summaryIndex)
            {
                summaryIndex = index;
                summary = candidate;
            }
        }

        var beforeSummary = text;
        var remark = string.Empty;
        if (summaryIndex >= 0)
        {
            beforeSummary = CleanPdfValue(text[..summaryIndex]);
            var afterSummary = CleanPdfValue(text[(summaryIndex + summary.Length)..]);
            if ((summary is "互联汇出" or "互联汇入") && !string.IsNullOrWhiteSpace(afterSummary))
            {
                var tokenMatch = Regex.Match(afterSummary, @"^(?<tail>\S+)(?:\s+(?<remark>.*))?$");
                summary = string.Concat(summary, tokenMatch.Groups["tail"].Value);
                remark = CleanPdfValue(tokenMatch.Groups["remark"].Value);
            }
            else
            {
                remark = afterSummary;
            }
        }
        else
        {
            var tokens = SplitWords(text).ToList();
            summary = tokens.Count > 0 ? tokens[^1] : string.Empty;
            beforeSummary = tokens.Count > 1 ? CleanPdfValue(string.Join(' ', tokens.Take(tokens.Count - 1))) : string.Empty;
        }

        var (oppositeBank, oppositeName) = SplitSpdbCorporateTextCounterparty(beforeSummary);
        return (oppositeBank, oppositeName, summary, remark);
    }

    private static (string OppositeBank, string OppositeName) SplitSpdbCorporateTextCounterparty(string value)
    {
        var text = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty);
        }

        var tokens = SplitWords(text).ToList();
        if (tokens.Count <= 1)
        {
            return (string.Empty, text);
        }

        for (var index = 0; index < tokens.Count - 1; index++)
        {
            var prefix = CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(index + 1)));
            if (prefix.EndsWith("支行", StringComparison.Ordinal)
                || prefix.EndsWith("分行营业部", StringComparison.Ordinal)
                || prefix.EndsWith("营业部", StringComparison.Ordinal)
                || prefix.EndsWith("有限公司", StringComparison.Ordinal)
                || prefix.EndsWith("银行", StringComparison.Ordinal))
            {
                return (
                    prefix,
                    CollapseChineseSeparatedWords(string.Join(' ', tokens.Skip(index + 1))));
            }
        }

        return (
            CollapseChineseSeparatedWords(tokens[0]),
            CollapseChineseSeparatedWords(string.Join(' ', tokens.Skip(1))));
    }

    private static void MergeSpdbCorporatePositionedRecords(IList<FlowRecord> targetRecords, IReadOnlyList<FlowRecord> positionedRecords)
    {
        var positionedByKey = positionedRecords
            .GroupBy(CreateSpdbCorporateRecordKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => new Queue<FlowRecord>(group), StringComparer.Ordinal);

        foreach (var target in targetRecords)
        {
            var key = CreateSpdbCorporateRecordKey(target);
            if (!positionedByKey.TryGetValue(key, out var candidates) || candidates.Count == 0)
            {
                continue;
            }

            var source = candidates.Dequeue();
            target.TradeMoney = source.TradeMoney ?? target.TradeMoney;
            target.DebitAmount = source.DebitAmount ?? target.DebitAmount;
            target.CreditAmount = source.CreditAmount ?? target.CreditAmount;
            target.IncomeAttribute = FirstNotBlank(source.IncomeAttribute, target.IncomeAttribute);
            target.IncomeFlag = FirstNotBlank(source.IncomeFlag, target.IncomeFlag);
            target.ProductBrief = FirstNotBlank(source.ProductBrief, target.ProductBrief);
            target.ProductName = FirstNotBlank(source.ProductName, target.ProductName);
            target.OppositeUsername = FirstNotBlank(source.OppositeUsername, target.OppositeUsername);
            target.OppositeBank = FirstNotBlank(source.OppositeBank, target.OppositeBank);
            target.Remark = FirstNotBlank(source.Remark, target.Remark);
            target.TradeExplain = FirstNotBlank(source.TradeExplain, target.TradeExplain);

            foreach (var item in source.ExtraFields)
            {
                if (!string.IsNullOrWhiteSpace(item.Value))
                {
                    target[item.Key] = item.Value;
                }
            }
        }
    }

    private static string CreateSpdbCorporateRecordKey(FlowRecord record)
    {
        var date = record.AccountTime?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        var balance = record.Balance.HasValue ? FormatMoney(record.Balance.Value) : string.Empty;
        var amount = record.TradeMoney.HasValue ? FormatMoney(Math.Abs(record.TradeMoney.Value)) : string.Empty;
        return string.Join('|', date, record.SerialNum, balance, amount);
    }

    private static bool TryParseCibCorporateTextRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var lines = group.Select(item => CleanPdfValue(item.Text))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
        if (lines.Count < 2)
        {
            return false;
        }

        var startMatch = Regex.Match(lines[0], @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<hour>\d{2}):$");
        var detailMatch = Regex.Match(lines[1], @"^(?<minuteSecond>\d{2}:\d{2})\s+(?<detail>.+)$");
        if (!startMatch.Success || !detailMatch.Success)
        {
            return false;
        }

        var detailTokens = SplitWords(detailMatch.Groups["detail"].Value).ToList();
        var moneyIndexes = detailTokens
            .Select((value, index) => new { value, index })
            .Where(item => IsPdfMoneyToken(item.value))
            .Select(item => item.index)
            .ToList();
        if (moneyIndexes.Count < 3)
        {
            return false;
        }

        var debitIndex = moneyIndexes[0];
        var creditIndex = moneyIndexes[1];
        var balanceIndex = moneyIndexes[2];
        var directionIndex = detailTokens.FindIndex(item => item is "支出" or "收入");
        if (debitIndex <= 0 || directionIndex < creditIndex || directionIndex > balanceIndex)
        {
            return false;
        }

        var beforeAmount = detailTokens.Take(debitIndex).ToList();
        var summary = CollapseChineseSeparatedWords(beforeAmount.Count > 0 ? beforeAmount[0] : string.Empty);
        var voucher = beforeAmount.Count > 1 ? CleanPdfValue(string.Concat(beforeAmount.Skip(1))) : string.Empty;
        var accountParts = new List<string>();
        var nameParts = new List<string>();
        foreach (var token in detailTokens.Skip(balanceIndex + 1))
        {
            var accountAndName = Regex.Match(
                token,
                @"^(?<account>\d+)(?<name>[\p{IsCJKUnifiedIdeographs}].*)$");
            if (accountAndName.Success)
            {
                accountParts.Add(accountAndName.Groups["account"].Value);
                nameParts.Add(accountAndName.Groups["name"].Value);
            }
            else if (Regex.IsMatch(token, @"^\d+$") && nameParts.Count == 0)
            {
                accountParts.Add(token);
            }
            else
            {
                nameParts.Add(token);
            }
        }

        foreach (var line in lines.Skip(2))
        {
            var accountAndName = Regex.Match(
                line,
                @"^(?<account>\d+)(?:\s+|(?=[\p{IsCJKUnifiedIdeographs}]))(?<name>[\p{IsCJKUnifiedIdeographs}].*)$");
            if (accountAndName.Success)
            {
                accountParts.Add(accountAndName.Groups["account"].Value);
                nameParts.Add(accountAndName.Groups["name"].Value);
            }
            else if (Regex.IsMatch(line, @"^\d+$"))
            {
                accountParts.Add(line);
            }
            else
            {
                nameParts.Add(line);
            }
        }

        var date = startMatch.Groups["date"].Value;
        var time = $"{startMatch.Groups["hour"].Value}:{detailMatch.Groups["minuteSecond"].Value}";
        var debitText = detailTokens[debitIndex];
        var creditText = detailTokens[creditIndex];
        var direction = detailTokens[directionIndex];
        var balanceText = detailTokens[balanceIndex];
        var oppositeAccount = CleanPdfValue(string.Concat(accountParts));
        var oppositeName = CollapseChineseSeparatedWords(string.Join(' ', nameParts));

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.VoucherNum = voucher;
        record.SequenceNum = voucher;
        record.OppositeAccount = oppositeAccount;
        record.OppositeUsername = oppositeName;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(record, debitText, creditText, "借方发生额", "贷方发生额", direction);

        SetFlowRaw(record, "交易日期", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? $"{date} {time}");
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "凭证号", voucher);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "交易对手名称", oppositeName);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "凭证种类", direction);
        SetFlowRaw(record, "业务产品种类", summary);
        return true;
    }

    private static bool TryParseCmbCorporateRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var lines = group
            .Select(item => CleanPdfValue(item.Text))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
        var joinedText = JoinGroupText(group);
        if (Regex.IsMatch(joinedText, @"^\d{8}\s+税款\s+", RegexOptions.CultureInvariant)
            && TryParseCmbCorporateTaxRecord(joinedText, bank, user, out record))
        {
            return true;
        }

        if (TryParseCmbCorporateFlatRecord(joinedText, bank, user, out record))
        {
            return true;
        }

        var dateLineIndex = lines.FindIndex(item => Regex.IsMatch(item, @"^\d{8}\s+"));
        if (dateLineIndex < 0)
        {
            return false;
        }

        var mainTokens = SplitWords(lines[dateLineIndex]).ToList();
        if (mainTokens.Count < 5 || !Regex.IsMatch(mainTokens[0], @"^\d{8}$"))
        {
            return false;
        }

        var moneyIndexes = mainTokens
            .Select((value, index) => new { value, index })
            .Where(item => IsPdfMoneyToken(item.value))
            .Select(item => item.index)
            .ToList();
        if (moneyIndexes.Count < 2)
        {
            return false;
        }

        var amountIndex = moneyIndexes[^2];
        var balanceIndex = moneyIndexes[^1];
        if (amountIndex < 2 || balanceIndex <= amountIndex)
        {
            return false;
        }

        var date = FormatCompactDate(mainTokens[0]);
        var productType = mainTokens[1];
        var beforeAmount = mainTokens.Skip(2).Take(amountIndex - 2).ToList();
        var serial = string.Empty;
        if (beforeAmount.Count > 0 && IsCorporateSerialToken(beforeAmount[0]))
        {
            serial = beforeAmount[0];
            beforeAmount.RemoveAt(0);
        }

        var summary = beforeAmount.Count > 0
            ? CollapseChineseSeparatedWords(string.Join(' ', beforeAmount))
            : productType;
        var amountText = mainTokens[amountIndex];
        var amount = ParseDoubleOrNull(amountText);
        var balanceText = mainTokens[balanceIndex];
        var oppositeName = CollapseChineseSeparatedWords(string.Join(' ', mainTokens.Skip(balanceIndex + 1)));
        var extraLines = lines.Take(dateLineIndex)
            .Concat(lines.Skip(dateLineIndex + 1))
            .ToList();
        var remark = CleanPdfValue(string.Join(' ', extraLines));

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.ProductType = productType;
        record.ProductName = productType;
        record.ProductBrief = summary;
        record.SerialNum = serial;
        record.VoucherNum = serial;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        record.OppositeUsername = oppositeName;
        record.Remark = remark;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "记帐日期", date);
        SetFlowRaw(record, "帐户代码", record.Account);
        SetFlowRaw(record, "货币", record.Currency);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "联机余额", balanceText);
        SetFlowRaw(record, "交易流水号", serial);
        SetFlowRaw(record, "摘要代码", summary);
        SetFlowRaw(record, "对手户名", oppositeName);
        SetFlowRaw(record, "记帐时间", date);
        SetFlowRaw(record, "业务类型", productType);
        SetFlowRaw(record, "备注", remark);
        return true;
    }

    private static bool TryParseCmbCorporateTaxRecord(
        string text,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var match = Regex.Match(
            CleanPdfValue(text),
            @"^(?<date>\d{8})\s+(?<type>税款)\s+(?<middle>.+?)\s+(?<amount>[+\-−]?\d[\d,]*\.\d{2})\s+(?<balance>[+\-−]?\d[\d,]*\.\d{2})(?:\s+(?<opposite>.+))?$",
            RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            return false;
        }

        var middleTokens = SplitWords(match.Groups["middle"].Value).ToList();
        var serialParts = new List<string>();
        while (middleTokens.Count > 0 && Regex.IsMatch(middleTokens[0], @"^\d+$"))
        {
            serialParts.Add(middleTokens[0]);
            middleTokens.RemoveAt(0);
        }

        var date = FormatCompactDate(match.Groups["date"].Value);
        var productType = match.Groups["type"].Value;
        var serial = CleanPdfValue(string.Concat(serialParts));
        var summary = middleTokens.Count > 0
            ? CollapseChineseSeparatedWords(string.Join(' ', middleTokens))
            : productType;
        var amountText = match.Groups["amount"].Value.Replace('−', '-');
        var balanceText = match.Groups["balance"].Value.Replace('−', '-');
        var amount = ParseDoubleOrNull(amountText);
        var oppositeName = CleanPdfValue(match.Groups["opposite"].Value);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.ProductType = productType;
        record.ProductName = productType;
        record.ProductBrief = summary;
        record.SerialNum = serial;
        record.VoucherNum = serial;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        record.OppositeUsername = oppositeName;
        record.Remark = summary;
        record.TradeExplain = summary;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "记帐日期", date);
        SetFlowRaw(record, "帐户代码", record.Account);
        SetFlowRaw(record, "货币", record.Currency);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "联机余额", balanceText);
        SetFlowRaw(record, "交易流水号", serial);
        SetFlowRaw(record, "摘要代码", summary);
        SetFlowRaw(record, "对手户名", oppositeName);
        SetFlowRaw(record, "记帐时间", date);
        SetFlowRaw(record, "业务类型", productType);
        SetFlowRaw(record, "备注", summary);
        return true;
    }

    private static bool TryParseCmbCorporateFlatRecord(
        string text,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var match = Regex.Match(
            CleanPdfValue(text),
            @"^(?<date>\d{8})\s+(?<type>\S+)(?:\s+(?<middle>.*?))?\s+(?<amount>[+\-−]?\d[\d,]*\.\d{2})\s+(?<balance>[+\-−]?\d[\d,]*\.\d{2})(?:\s+(?<opposite>.+))?$",
            RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            return false;
        }

        var middleTokens = SplitWords(match.Groups["middle"].Value).ToList();
        var serial = string.Empty;
        if (middleTokens.Count > 0 && IsCorporateSerialToken(middleTokens[0]))
        {
            serial = middleTokens[0];
            middleTokens.RemoveAt(0);
        }

        var date = FormatCompactDate(match.Groups["date"].Value);
        var productType = match.Groups["type"].Value;
        var summary = middleTokens.Count > 0
            ? CollapseChineseSeparatedWords(string.Join(' ', middleTokens))
            : productType;
        var amountText = match.Groups["amount"].Value.Replace('−', '-');
        var balanceText = match.Groups["balance"].Value.Replace('−', '-');
        var amount = ParseDoubleOrNull(amountText);
        var oppositeName = CleanPdfValue(match.Groups["opposite"].Value);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.ProductType = productType;
        record.ProductName = productType;
        record.ProductBrief = summary;
        record.SerialNum = serial;
        record.VoucherNum = serial;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        record.OppositeUsername = oppositeName;
        record.Remark = summary == productType ? string.Empty : summary;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "记帐日期", date);
        SetFlowRaw(record, "帐户代码", record.Account);
        SetFlowRaw(record, "货币", record.Currency);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "联机余额", balanceText);
        SetFlowRaw(record, "交易流水号", serial);
        SetFlowRaw(record, "摘要代码", summary);
        SetFlowRaw(record, "对手户名", oppositeName);
        SetFlowRaw(record, "记帐时间", date);
        SetFlowRaw(record, "业务类型", productType);
        SetFlowRaw(record, "备注", record.Remark);
        return true;
    }

    private static bool TryParseBocCorporateRecord(
        PdfTableRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var sequence = GetTableCell(row, 0);
        var accountDate = FormatShortBankDate(GetTableCell(row, 1));
        var interestDate = FormatShortBankDate(GetTableCell(row, 2));
        var tradeType = GetTableCell(row, 3);
        var voucher = GetTableCell(row, 4);
        var detail = GetTableCell(row, 5);
        var debitText = GetTableCell(row, 6);
        var creditText = GetTableCell(row, 7);
        var balanceText = GetTableCell(row, 8);
        var reference = GetTableCell(row, 9);
        var note = GetTableCell(row, 10);
        if (!Regex.IsMatch(sequence, @"^\d+$") || !Regex.IsMatch(accountDate, @"^\d{4}-\d{2}-\d{2}$"))
        {
            return false;
        }

        var (oppositeName, oppositeBank) = SplitBocCorporateCounterparty(note);
        var templateDetail = NormalizeBocCorporateTemplateDetail(detail);
        var detailParts = SplitBocCorporateDetail(templateDetail);
        // The statement's narrow "凭证" column and the following combined detail
        // column are separate template fields. Do not move the first detail token
        // into the narrow column, otherwise the printed layout wraps vertically.
        var voucherNumber = CleanPdfValue(voucher);
        var voucherBusiness = detailParts.VoucherBusiness;
        var businessNumber = detailParts.BusinessNumber;
        var usage = detailParts.Usage;
        var summary = FirstNotBlank(detailParts.Summary, usage, voucherBusiness);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(accountDate);
        record.SequenceNum = sequence;
        record.ProductType = tradeType;
        record.ProductName = tradeType;
        record.ProductBrief = summary;
        record.ProductCode = businessNumber;
        record.VoucherType = voucherNumber;
        record.VoucherNum = templateDetail;
        record.SerialNum = reference;
        record.LogNum = reference;
        record.Usage = usage;
        record.AppNum = businessNumber;
        record.Remark = note;
        record.OppositeUsername = oppositeName;
        record.OppositeBank = oppositeBank;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(record, debitText, creditText, "借方发生额", "贷方发生额");

        SetFlowRaw(record, "序号", sequence);
        SetFlowRaw(record, "记账日", accountDate);
        SetFlowRaw(record, "起息日", interestDate);
        SetFlowRaw(record, "交易类型", tradeType);
        SetFlowRaw(record, "凭证", voucherNumber);
        SetFlowRaw(record, "凭证号码业务编号用途摘要", templateDetail);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "机构柜员流水", reference);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方开户行", oppositeBank);
        SetFlowRaw(record, "备注", note);
        SetFlowRaw(record, "\u51ed\u8bc1\u53f7\u7801\u4e1a\u52a1", voucherBusiness);
        SetFlowRaw(record, "\u51ed\u8bc1\u53f7\u7801", templateDetail);
        SetFlowRaw(record, "\u4e1a\u52a1\u7f16\u53f7", businessNumber);
        SetFlowRaw(record, "\u7528\u9014", usage);
        SetFlowRaw(record, "\u6458\u8981", summary);
        return true;
    }

    private static IReadOnlyList<PdfPositionedRow> BuildCmbCorporatePositionedRows(IReadOnlyList<PdfTextWord> words)
    {
        var columns = new[]
        {
            new PdfPositionedColumnSpec("Date", 20, 52),
            new PdfPositionedColumnSpec("BusinessType", 52, 94),
            new PdfPositionedColumnSpec("BillNo", 94, 140),
            new PdfPositionedColumnSpec("Description", 140, 260),
            new PdfPositionedColumnSpec("Amount", 260, 345),
            new PdfPositionedColumnSpec("Balance", 345, 425),
            new PdfPositionedColumnSpec("Counterparty", 425, 575)
        };

        return BuildPositionedRowsWithTopLead(
            words,
            columns,
            IsCmbCorporateHeaderWord,
            IsCmbCorporateFooterWord,
            @"^\d{8}$",
            52,
            125,
            5);
    }

    private static bool IsCmbCorporateHeaderWord(PdfTextWord word)
    {
        return word.Text is "日期" or "业务类型" or "票据号" or "摘要" or "借方/贷方金额" or "余额" or "对手户名"
            or "Date" or "Business" or "Bill" or "Description" or "Debit/Credit" or "Balance" or "Counterparty";
    }

    private static bool IsCmbCorporateFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return value.StartsWith("第", StringComparison.Ordinal)
            || value.StartsWith("期末余额", StringComparison.Ordinal)
            || value.StartsWith("特别提示", StringComparison.Ordinal)
            || value.StartsWith("Special", StringComparison.Ordinal);
    }

    private static bool TryParseCmbCorporatePositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var dateText = GetPositionedCell(row, "Date");
        var businessType = GetPositionedCell(row, "BusinessType");
        var billNumber = GetPositionedCell(row, "BillNo");
        var description = GetPositionedCell(row, "Description");
        var amountText = GetPositionedCell(row, "Amount").Replace('−', '-');
        var balanceText = GetPositionedCell(row, "Balance").Replace('−', '-');
        var counterparty = GetPositionedCell(row, "Counterparty");
        if (!Regex.IsMatch(dateText, @"^\d{8}$")
            || !IsPdfMoneyToken(amountText)
            || !IsPdfMoneyToken(balanceText))
        {
            return false;
        }

        var date = FormatCompactDate(dateText);
        var amount = ParseDoubleOrNull(amountText);
        var summary = FirstNotBlank(description, businessType);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.ProductType = businessType;
        record.ProductName = businessType;
        record.ProductBrief = summary;
        record.SerialNum = billNumber;
        record.VoucherNum = billNumber;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        record.OppositeUsername = counterparty;
        record.Remark = string.Equals(summary, businessType, StringComparison.Ordinal) ? string.Empty : summary;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "记帐日期", date);
        SetFlowRaw(record, "帐户代码", record.Account);
        SetFlowRaw(record, "货币", record.Currency);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "联机余额", balanceText);
        SetFlowRaw(record, "交易流水号", billNumber);
        SetFlowRaw(record, "摘要代码", summary);
        SetFlowRaw(record, "对手户名", counterparty);
        SetFlowRaw(record, "记帐时间", date);
        SetFlowRaw(record, "业务类型", businessType);
        SetFlowRaw(record, "备注", record.Remark);
        return true;
    }

    private static bool TryParseCiticCorporateRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = GetPositionedCell(row, "Date");
        var debitText = GetPositionedCell(row, "Debit");
        var creditText = GetPositionedCell(row, "Credit");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$")
            || (string.IsNullOrWhiteSpace(debitText) && string.IsNullOrWhiteSpace(creditText)))
        {
            return false;
        }

        var tellerSerial = GetPositionedCell(row, "TellerSerial");
        var summary = GetPositionedCell(row, "Summary");
        var oppositeAccount = GetPositionedCell(row, "OppositeAccount");
        var oppositeName = GetPositionedCell(row, "OppositeName");
        var fundBook = GetPositionedCell(row, "FundBook");

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        // The source statement exposes this value as "柜员交易号". It is not a
        // core serial number, so keep it in the field used by that exact column.
        record.OperatorNum = tellerSerial;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.OppositeAccount = oppositeAccount;
        record.OppositeUsername = oppositeName;
        record.ProductType = fundBook;
        record.Currency = FirstNotBlank(user.Currency, "人民币");
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        ApplyCorporateDebitCredit(record, debitText, creditText, "借方", "贷方");

        SetFlowRaw(record, "交易日期", date);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "柜员交易号", tellerSerial);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "动账资金分簿", fundBook);
        return true;
    }

    private static bool TryParseBocPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = NormalizeBocPositionedCell(GetPositionedCell(row, "Date"));
        var time = NormalizeBocPositionedCell(GetPositionedCell(row, "Time"));
        var amountText = NormalizeBocPositionedCell(GetPositionedCell(row, "Amount"));
        var balanceText = NormalizeBocPositionedCell(GetPositionedCell(row, "Balance"));
        var amount = ParseDoubleOrNull(amountText);
        if (!Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$")
            || !Regex.IsMatch(time, @"^\d{2}:\d{2}:\d{2}$")
            || !amount.HasValue
            || !ParseDoubleOrNull(balanceText).HasValue)
        {
            return false;
        }

        var remark = NormalizeBocPositionedCell(GetPositionedCell(row, "Remark"));
        var oppositeName = NormalizeBocPositionedCell(GetPositionedCell(row, "OppositeName"));
        if (string.IsNullOrWhiteSpace(oppositeName)
            && TrySplitRepeatedBocValue(remark, out var splitRemark, out var splitOppositeName))
        {
            remark = splitRemark;
            oppositeName = splitOppositeName;
        }

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.Currency = NormalizeBocPositionedCell(GetPositionedCell(row, "Currency"));
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.BalanceAmount = record.Balance;
        record.ProductName = NormalizeBocPositionedCell(GetPositionedCell(row, "ProductName"));
        record.ProductBrief = record.ProductName;
        record.TradeChannel = NormalizeBocPositionedCell(GetPositionedCell(row, "Channel"));
        record.TradePlace = NormalizeBocPositionedCell(GetPositionedCell(row, "TradePlace"));
        record.Remark = remark;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = NormalizeBocOppositeAccount(GetPositionedCell(row, "OppositeAccount"));
        record.OppositeBank = NormalizeBocPositionedCell(GetPositionedCell(row, "OppositeBank"));

        SetFlowRaw(record, "记账日期", date);
        SetFlowRaw(record, "记账时间", time);
        SetFlowRaw(record, "交易日期", date);
        SetFlowRaw(record, "交易时间", time);
        SetFlowRaw(record, "币别", record.Currency);
        SetFlowRaw(record, "金额", amountText);
        SetFlowRaw(record, "余额", balanceText);
        SetFlowRaw(record, "交易名称", record.ProductName);
        SetFlowRaw(record, "渠道", record.TradeChannel);
        SetFlowRaw(record, "网点名称", record.TradePlace);
        SetFlowRaw(record, "附言", record.Remark);
        SetFlowRaw(record, "对方账户名", record.OppositeUsername);
        SetFlowRaw(record, "对方卡号账号", record.OppositeAccount);
        SetFlowRaw(record, "对方开户行", record.OppositeBank);
        return true;
    }

    private static bool IsBocPositionedHeaderWord(PdfTextWord word)
    {
        return word.Text is "记账日期" or "记账时间" or "币别" or "金额" or "余额"
            or "交易名称" or "渠道" or "网点名称" or "附言" or "对方账户名"
            or "对方卡号/账号" or "对方开户行";
    }

    private static bool IsBocPositionedFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return value.Contains("END", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("温馨提示", StringComparison.Ordinal)
            || value.StartsWith("第", StringComparison.Ordinal) && value.Contains("页", StringComparison.Ordinal)
            || value.StartsWith("账号：", StringComparison.Ordinal)
            || value.StartsWith("客户姓名：", StringComparison.Ordinal)
            || value.StartsWith("借方发生数：", StringComparison.Ordinal)
            || value.StartsWith("贷方发生数：", StringComparison.Ordinal)
            || value.StartsWith("按收支筛选：", StringComparison.Ordinal)
            || value.StartsWith("按币种筛选：", StringComparison.Ordinal)
            || value.StartsWith("打印时间：", StringComparison.Ordinal);
    }

    private static string NormalizeBocPositionedCell(string value)
    {
        var normalized = CleanPdfValue(value);
        return Regex.IsMatch(normalized, @"^-+$") ? string.Empty : normalized;
    }

    private static string NormalizeBocOppositeAccount(string value)
    {
        var normalized = NormalizeBocPositionedCell(value);
        return Regex.Replace(normalized, @"^(?<account>\d{8})N$", "${account}      N");
    }

    private static bool TrySplitRepeatedBocValue(string value, out string first, out string second)
    {
        first = string.Empty;
        second = string.Empty;
        if (value.Length < 2 || value.Length % 2 != 0)
        {
            return false;
        }

        var halfLength = value.Length / 2;
        var candidate = value[..halfLength];
        if (!string.Equals(candidate, value[halfLength..], StringComparison.Ordinal))
        {
            return false;
        }

        first = candidate;
        second = candidate;
        return true;
    }

    private static bool TryParseBocRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = JoinGroupText(group);
        var match = Regex.Match(text, @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>\d{2}:\d{2}:\d{2})\s+(?<currency>\S+)\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})\s+(?<rest>.+)$");
        if (!match.Success)
        {
            return false;
        }

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = user.AccountNo;
        record.AccountTime = ParseDateTimeOrNull($"{match.Groups["date"].Value} {match.Groups["time"].Value}");
        record.Currency = CleanPdfValue(match.Groups["currency"].Value);
        record.TradeMoney = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);

        var rest = SplitWords(match.Groups["rest"].Value);
        if (rest.Count < 2)
        {
            return false;
        }

        record.ProductName = CleanPdfValue(rest[0]);
        record.ProductBrief = record.ProductName;
        record.TradeChannel = CleanPdfValue(rest[1]);
        var remainder = rest.Skip(2).ToList();
        var accountIndex = FindLastCounterpartyAccountIndex(remainder);
        if (accountIndex >= 0)
        {
            record.OppositeAccount = CleanPdfValue(remainder[accountIndex]);
            record.OppositeBank = CleanPdfValue(string.Join(' ', remainder.Skip(accountIndex + 1)));
            var beforeAccount = remainder.Take(accountIndex).ToList();
            SplitBocBeforeCounterparty(beforeAccount, out var tradePlace, out var remark, out var oppositeName);
            record.TradePlace = tradePlace;
            record.Remark = remark;
            record.OppositeUsername = oppositeName;
        }
        else
        {
            record.Remark = CleanPdfValue(string.Join(' ', remainder));
        }

        SetFlowRaw(record, "记账日期", match.Groups["date"].Value);
        SetFlowRaw(record, "记账时间", match.Groups["time"].Value);
        SetFlowRaw(record, "币别", record.Currency);
        SetFlowRaw(record, "金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "交易名称", record.ProductName);
        SetFlowRaw(record, "渠道", record.TradeChannel);
        SetFlowRaw(record, "网点名称", record.TradePlace);
        SetFlowRaw(record, "附言", record.Remark);
        SetFlowRaw(record, "对方账户名", record.OppositeUsername);
        SetFlowRaw(record, "对方卡号账号", record.OppositeAccount);
        SetFlowRaw(record, "对方开户行", record.OppositeBank);
        return true;
    }

    private static bool TryParseIcbcRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (group.Count == 0)
        {
            return false;
        }

        var date = group[0].Text.Trim();
        var text = JoinGroupText(group.Skip(1));
        var match = Regex.Match(text, @"^(?<time>\d{2}:\d{2}:\d{2})\s+(?<account>\d+)\s+(?<store>\S+)\s+(?<seq>\S+)\s+(?<currency>\S+)\s+(?<cash>\S+)\s+(?<summary>.+?)\s+(?<area>\d{4})\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})\s+(?<channel>.+)$");
        var hasCashCheck = match.Success;
        if (!match.Success)
        {
            match = Regex.Match(text, @"^(?<time>\d{2}:\d{2}:\d{2})\s+(?<account>\d+)\s+(?<store>\S+)\s+(?<seq>\S+)\s+(?<currency>\S+)\s+(?<summary>.+?)\s+(?<area>\d{4})\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})\s+(?<channel>.+)$");
        }
        if (!match.Success)
        {
            return false;
        }

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = CleanPdfValue(match.Groups["account"].Value);
        record.AccountTime = ParseDateTimeOrNull($"{date} {match.Groups["time"].Value}");
        record.ProductType = CleanPdfValue(match.Groups["store"].Value);
        record.SequenceNum = CleanPdfValue(match.Groups["seq"].Value);
        record.Currency = CleanPdfValue(match.Groups["currency"].Value);
        record.CashCheck = hasCashCheck ? CleanPdfValue(match.Groups["cash"].Value) : string.Empty;
        record.ProductBrief = CleanPdfValue(match.Groups["summary"].Value);
        record.TradeExplain = record.ProductBrief;
        record.AreaNum = CleanPdfValue(match.Groups["area"].Value);
        record.TradeMoney = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        SplitIcbcCounterpartyTail(
            match.Groups["channel"].Value,
            out var oppositeUsername,
            out var oppositeAccount,
            out var tradeChannel);
        record.OppositeUsername = oppositeUsername;
        record.OppositeAccount = oppositeAccount;
        record.TradeChannel = tradeChannel;
        record.InterfacePage = record.TradeChannel;

        SetFlowRaw(record, "工作日期", date);
        SetFlowRaw(record, "帐号", record.Account);
        SetFlowRaw(record, "储种", record.ProductType);
        SetFlowRaw(record, "序号", record.SequenceNum);
        SetFlowRaw(record, "币种", record.Currency);
        SetFlowRaw(record, "钞汇", record.CashCheck);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "注释", record.TradeExplain);
        SetFlowRaw(record, "地区", record.AreaNum);
        SetFlowRaw(record, "收入/支出金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "发生额", match.Groups["amount"].Value);
        SetFlowRaw(record, "余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "渠道", record.TradeChannel);
        SetFlowRaw(record, "界面", record.InterfacePage);
        return true;
    }

    private static void SplitIcbcCounterpartyTail(
        string value,
        out string oppositeUsername,
        out string oppositeAccount,
        out string tradeChannel)
    {
        oppositeUsername = string.Empty;
        oppositeAccount = string.Empty;
        tradeChannel = string.Empty;

        var tail = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(tail))
        {
            return;
        }

        // A page-end electronic seal is placed directly after the last table row
        // in some ICBC PDFs and shares the same extracted text line.
        tail = Regex.Replace(tail, @"业务专用章.*$", string.Empty).Trim();

        var emptyCounterpartyMatch = Regex.Match(
            tail,
            @"^(?:（空）|\(空\))\s*(?:（空）|\(空\))\s*(?<channel>.+)$");
        if (emptyCounterpartyMatch.Success)
        {
            tradeChannel = CleanPdfValue(emptyCounterpartyMatch.Groups["channel"].Value);
            return;
        }

        var matchedChannel = IcbcPersonalChannels
            .Select(channel => new
            {
                Channel = channel,
                Index = tail.LastIndexOf(channel, StringComparison.Ordinal)
            })
            .Where(match => match.Index >= 0)
            .OrderByDescending(match => match.Index)
            .ThenByDescending(match => match.Channel.Length)
            .FirstOrDefault();
        if (matchedChannel is null)
        {
            tradeChannel = tail;
            return;
        }

        tradeChannel = matchedChannel.Channel;
        var counterparty = tail[..matchedChannel.Index].Trim();
        var accountMatch = Regex.Match(counterparty, @"(?<account>\d{4}\*{4}\d{4}|\d{8,})$");
        if (!accountMatch.Success)
        {
            oppositeUsername = CleanPdfValue(counterparty);
            return;
        }

        oppositeUsername = CleanPdfValue(counterparty[..accountMatch.Index]);
        oppositeAccount = CleanPdfValue(accountMatch.Groups["account"].Value);
    }

    private static void NormalizeIcbcImportedCounterpartyFields(FlowRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.TradeChannel)
            || !string.IsNullOrWhiteSpace(record.OppositeUsername)
            || !string.IsNullOrWhiteSpace(record.OppositeAccount))
        {
            return;
        }

        SplitIcbcCounterpartyTail(
            record.TradeChannel,
            out var oppositeUsername,
            out var oppositeAccount,
            out var tradeChannel);
        if (string.IsNullOrWhiteSpace(oppositeUsername)
            && string.IsNullOrWhiteSpace(oppositeAccount))
        {
            return;
        }

        record.OppositeUsername = oppositeUsername;
        record.OppositeAccount = oppositeAccount;
        record.TradeChannel = tradeChannel;
        record.InterfacePage = tradeChannel;
        SetFlowRaw(record, "对方户名", oppositeUsername);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "渠道", tradeChannel);
        SetFlowRaw(record, "界面", tradeChannel);
    }

    private static bool TryParseCcbRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var startIndex = Enumerable.Range(0, group.Count)
            .FirstOrDefault(index => IsCcbAnyRecordStart(group, index), -1);
        if (startIndex < 0)
        {
            return false;
        }

        var prefix = JoinGroupText(group.Take(startIndex));
        // In this CCB statement layout, PdfPig may insert a space after the
        // decimal point in thousands-formatted amounts (for example,
        // "-3,000. 00"). Normalize it before applying the row expression and
        // parsing the monetary fields.
        var text = NormalizeCcbMoneySpacing(JoinGroupText(group.Skip(startIndex)));
        var match = Regex.Match(text, @"^(?<seq>\d+)\s+(?<summary>.+?)\s+(?<date>\d{8})\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})(?:\s+(?<rest>.*))?$");
        var hasSummaryColumn = match.Success;
        if (!match.Success)
        {
            match = Regex.Match(text, @"^(?<seq>\d+)\s+(?<date>\d{8})\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})(?:\s+(?<rest>.*))?$");
        }

        if (!match.Success)
        {
            return false;
        }

        var rest = FirstNotBlank(prefix, match.Groups["rest"].Value) == prefix
            ? CleanPdfValue($"{prefix} {match.Groups["rest"].Value}")
            : CleanPdfValue(match.Groups["rest"].Value);
        var summary = hasSummaryColumn
            ? CleanCcbSummary(match.Groups["summary"].Value)
            : FirstNotBlank(ExtractCcbPrefixSummary(prefix), ExtractCcbRestSummary(match.Groups["rest"].Value));
        var (place, oppositeAccount, oppositeName) = SplitCcbPlaceAndCounterparty(rest);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.CardNo, user.AccountNo);
        record.SequenceNum = CleanPdfValue(match.Groups["seq"].Value);
        record.ProductBrief = summary;
        record.AccountTime = ParseDateTimeOrNull(match.Groups["date"].Value);
        record.TradeMoney = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.TradePlace = CleanPdfValue(place);
        record.Remark = record.TradePlace;
        record.OppositeAccount = CleanPdfValue(oppositeAccount);
        record.OppositeUsername = CleanPdfValue(oppositeName);

        SetFlowRaw(record, "序号", record.SequenceNum);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "交易日期", match.Groups["date"].Value);
        SetFlowRaw(record, "交易金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "帐户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "账户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "交易地点/附言", record.TradePlace);
        SetFlowRaw(record, "商户网点号及名称", record.TradePlace);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        return true;
    }

    private static bool TryParseCmbcRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (group.Count == 0)
        {
            return false;
        }

        var first = group[0].Text.Trim();
        var text = JoinGroupText(group.Skip(1));
        var match = Regex.Match(text, @"^(?<date>\d{4}/\d{2}/\d{2})\s+(?<time>\d{2}:\d{2}:\d{2})\s+(?<summary>.+?)\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})\s+(?<cash>\S+)(?:\s+(?<channel>\S+))?(?:\s+(?<net>\S+))?(?:\s+(?<after>.*))?$");
        if (!match.Success)
        {
            return false;
        }

        var (oppositeName, oppositeAccount, oppositeBank) = SplitNameAccountBank(match.Groups["after"].Value);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.CardNo, user.AccountNo);
        record.VoucherType = string.IsNullOrWhiteSpace(first) ? string.Empty : "卡";
        record.VoucherNum = CleanPdfValue(first);
        record.AccountTime = ParseDateTimeOrNull($"{match.Groups["date"].Value} {match.Groups["time"].Value}");
        record.ProductBrief = CleanPdfValue(match.Groups["summary"].Value);
        record.TradeMoney = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.CashCheck = CleanPdfValue(match.Groups["cash"].Value);
        record.TradeChannel = CleanPdfValue(match.Groups["channel"].Value);
        record.NetNum = CleanPdfValue(match.Groups["net"].Value);
        record.OppositeUsername = CleanPdfValue(oppositeName);
        record.OppositeAccount = CleanPdfValue(oppositeAccount);
        record.OppositeBank = CleanPdfValue(oppositeBank);

        SetFlowRaw(record, "凭证类型", record.VoucherType);
        SetFlowRaw(record, "凭证号码", record.VoucherNum);
        SetFlowRaw(record, "交易时间", $"{match.Groups["date"].Value} {match.Groups["time"].Value}");
        SetFlowRaw(record, "摘要信息", record.ProductBrief);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "交易金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "账户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "现转标志", record.CashCheck);
        SetFlowRaw(record, "交易渠道", record.TradeChannel);
        SetFlowRaw(record, "交易机构", record.NetNum);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方行名", record.OppositeBank);
        return true;
    }

    private static bool TryParseAbcRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = JoinGroupText(group);
        var match = Regex.Match(text, @"^(?<date>\d{8})(?:\s+(?<time>\d{6}))?\s+(?<summary>\S+)\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})(?:\s+(?<rest>.*))?$");
        if (!match.Success)
        {
            return false;
        }

        var rest = RemoveAbcHeaderTail(match.Groups["rest"].Value);
        var (oppositeName, logNumber, channel, remark) = SplitAbcRemainder(rest);
        channel = NormalizeAbcTradeChannel(channel);
        var hasTime = match.Groups["time"].Success && !string.IsNullOrWhiteSpace(match.Groups["time"].Value);
        var summary = CleanPdfValue(match.Groups["summary"].Value);
        if (!hasTime && IsAbcInterestSummary(summary) && string.IsNullOrWhiteSpace(remark) && !string.IsNullOrWhiteSpace(channel))
        {
            remark = channel;
            channel = string.Empty;
        }

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.CardNo, user.AccountNo);
        record.AccountTime = ParseDateTimeOrNull(hasTime ? $"{match.Groups["date"].Value} {match.Groups["time"].Value}" : match.Groups["date"].Value);
        record.ProductBrief = summary;
        record.TradeMoney = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.OppositeUsername = CleanAbcPersonalFieldValue(oppositeName);
        record.LogNum = CleanPdfValue(logNumber);
        record.TradeChannel = CleanPdfValue(channel);
        record.Remark = CleanPdfValue(remark);

        SetFlowRaw(record, "日期", match.Groups["date"].Value);
        SetFlowRaw(record, "交易时间", match.Groups["time"].Value);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "交易金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "本次余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "余额", match.Groups["balance"].Value);
        SetAbcFlowRaw(record, "对手信息", record.OppositeUsername);
        SetAbcFlowRaw(record, "户名", record.OppositeUsername);
        SetAbcFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方开户行", record.OppositeBank);
        SetFlowRaw(record, "日志号", record.LogNum);
        SetFlowRaw(record, "交易渠道", record.TradeChannel);
        SetFlowRaw(record, "交易附言", record.Remark);
        SetFlowRaw(record, "附言", record.Remark);
        return true;
    }

    private static bool TryParseAbcPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var date = GetPositionedCell(row, "Date");
        var time = GetPositionedCell(row, "Time");
        var summary = GetPositionedCell(row, "Summary");
        var amountText = GetPositionedCell(row, "Amount");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(date, @"^\d{8}$")
            || (!string.IsNullOrWhiteSpace(time) && !Regex.IsMatch(time, @"^\d{6}$"))
            || string.IsNullOrWhiteSpace(summary)
            || !PdfImportTabularMapper.TryParseDouble(amountText, out _)
            || !PdfImportTabularMapper.TryParseDouble(balanceText, out _))
        {
            return false;
        }

        var oppositeInfo = GetPositionedCell(row, "OppositeInfo");
        var logNumber = GetPositionedCell(row, "LogNumber");
        var channel = NormalizeAbcTradeChannel(GetPositionedCell(row, "Channel"));
        var remark = GetPositionedCell(row, "Remark");
        var hasTime = !string.IsNullOrWhiteSpace(time);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.CardNo, user.AccountNo);
        record.AccountTime = ParseDateTimeOrNull(hasTime ? $"{date} {time}" : date);
        record.ProductBrief = CleanPdfValue(summary);
        record.TradeMoney = ParseDoubleOrNull(amountText);
        record.Balance = ParseDoubleOrNull(balanceText);
        record.OppositeUsername = CleanAbcPersonalFieldValue(oppositeInfo);
        record.LogNum = CleanPdfValue(logNumber);
        record.TradeChannel = CleanPdfValue(channel);
        record.Remark = CleanPdfValue(remark);

        SetFlowRaw(record, "日期", date);
        SetFlowRaw(record, "交易时间", time);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "本次余额", balanceText);
        SetFlowRaw(record, "余额", balanceText);
        SetAbcFlowRaw(record, "对手信息", record.OppositeUsername);
        SetAbcFlowRaw(record, "户名", record.OppositeUsername);
        SetAbcFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "日志号", record.LogNum);
        SetFlowRaw(record, "交易渠道", record.TradeChannel);
        SetFlowRaw(record, "交易附言", record.Remark);
        SetFlowRaw(record, "附言", record.Remark);
        return true;
    }

    private static bool TryParsePingAnRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = JoinGroupText(group);
        var match = Regex.Match(text, @"^(?<seq>\d+)\s+(?<date>\d{4}-\d{2}-\d{2})\s+(?<amount>[+-]?\d[\d,]*(?:\.\d+)?)\s+(?<balance>[+-]?\d[\d,]*(?:\.\d+)?)\s+(?<rest>.+)$");
        if (!match.Success)
        {
            return false;
        }

        var tokens = SplitWords(match.Groups["rest"].Value).ToList();
        if (tokens.Count < 2)
        {
            return false;
        }

        var tradePlace = CleanPdfValue(tokens[0]);
        var summaryIndex = 1;
        var summary = CleanPdfValue(tokens[summaryIndex]);
        if (summary == "银联贷记交易入" && summaryIndex + 1 < tokens.Count && tokens[summaryIndex + 1] == "账")
        {
            summary = "银联贷记交易入账";
            summaryIndex++;
        }

        var afterSummary = tokens.Skip(summaryIndex + 1).ToList();
        var (note, oppositeName, oppositeAccount, oppositeBank) = SplitPingAnCounterparty(afterSummary);
        var counterparty = BuildPingAnCounterpartyText(oppositeBank, oppositeName, oppositeAccount);
        var counterpartyInfo = SplitPingAnCounterpartyInformation(counterparty);
        var amount = ParseDoubleOrNull(match.Groups["amount"].Value);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.SequenceNum = CleanPdfValue(match.Groups["seq"].Value);
        record.AccountTime = ParseDateTimeOrNull(match.Groups["date"].Value);
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.TradePlace = tradePlace;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.Remark = note;
        record.OppositeUsername = counterpartyInfo.AccountName;
        record.OppositeAccount = counterpartyInfo.AccountNumber;
        record.OppositeBank = counterpartyInfo.CounterpartyBank;
        record.MerchantName = counterpartyInfo.SecondaryMerchantName;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "交易日期", match.Groups["date"].Value);
        SetFlowRaw(record, "交易网点", record.TradePlace);
        SetFlowRaw(record, "交易地点", record.TradePlace);
        SetFlowRaw(record, "起息日", match.Groups["date"].Value);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "摘要2", record.Remark);
        SetFlowRaw(record, "摘要3", record.OppositeUsername);
        SetFlowRaw(record, "借方发生额", amount is < 0 ? FormatMoney(Math.Abs(amount.Value)) : string.Empty);
        SetFlowRaw(record, "贷方发生额", amount is > 0 ? FormatMoney(amount.Value) : string.Empty);
        SetFlowRaw(record, "账户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "传票号码", record.SequenceNum);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方开户行", record.OppositeBank);
        SetFlowRaw(record, "交易对手行", record.OppositeBank);
        SetFlowRaw(record, "交易对手户名", record.OppositeUsername);
        SetFlowRaw(record, "二级商户名称", record.MerchantName);
        SetFlowRaw(record, "交易对手账号", record.OppositeAccount);
        SetFlowRaw(record, "*交易对手信息", counterparty);
        SetFlowRaw(record, "交易对手信息", counterparty);
        SetFlowRaw(record, "留言", record.Remark);
        SetFlowRaw(record, "流水号", record.SequenceNum);
        return true;
    }

    private static bool TryParsePingAnPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var sequence = GetPositionedCell(row, "Sequence");
        var date = GetPositionedCell(row, "Date");
        var amountText = GetPositionedCell(row, "Amount");
        var balanceText = GetPositionedCell(row, "Balance");
        if (!Regex.IsMatch(sequence, @"^\d+$")
            || !Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$")
            || string.IsNullOrWhiteSpace(amountText)
            || string.IsNullOrWhiteSpace(balanceText))
        {
            return false;
        }

        var summary = GetPositionedCell(row, "Summary");
        var remark = GetPositionedCell(row, "Remark");
        var extractedCounterparty = GetPositionedCell(row, "Counterparty");
        var counterparty = IsPingAnInterestSummary(summary)
            ? string.Empty
            : extractedCounterparty;
        var counterpartyInfo = string.IsNullOrWhiteSpace(counterparty)
            ? PingAnCounterpartyInformation.Empty
            : SplitPingAnCounterpartyInformation(counterparty);
        var amount = ParseDoubleOrNull(amountText);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.SequenceNum = sequence;
        record.AccountTime = ParseDateTimeOrNull(date);
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.TradePlace = GetPositionedCell(row, "TradePlace");
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.TradeExplain = summary;
        record.Remark = remark;
        record.OppositeUsername = counterpartyInfo.AccountName;
        record.OppositeAccount = counterpartyInfo.AccountNumber;
        record.OppositeBank = counterpartyInfo.CounterpartyBank;
        record.MerchantName = counterpartyInfo.SecondaryMerchantName;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "交易日期", date);
        SetFlowRaw(record, "交易网点", record.TradePlace);
        SetFlowRaw(record, "交易地点", record.TradePlace);
        SetFlowRaw(record, "起息日", date);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "摘要2", record.Remark);
        SetFlowRaw(record, "摘要3", record.OppositeUsername);
        SetFlowRaw(record, "借方发生额", amount is < 0 ? FormatMoney(Math.Abs(amount.Value)) : string.Empty);
        SetFlowRaw(record, "贷方发生额", amount is > 0 ? FormatMoney(amount.Value) : string.Empty);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "传票号码", record.SequenceNum);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方开户行", record.OppositeBank);
        SetFlowRaw(record, "交易对手行", record.OppositeBank);
        SetFlowRaw(record, "交易对手户名", record.OppositeUsername);
        SetFlowRaw(record, "二级商户名称", record.MerchantName);
        SetFlowRaw(record, "交易对手账号", record.OppositeAccount);
        SetFlowRaw(record, "借贷发生额(借:-贷:+)", amountText);
        SetFlowRaw(record, "交易对方账户", record.OppositeAccount);
        SetFlowRaw(record, "交易对方户名", record.OppositeUsername);
        SetFlowRaw(record, "交易对方行名称", record.OppositeBank);
        SetFlowRaw(record, "*交易对手信息", counterparty);
        SetFlowRaw(record, "交易对手信息", counterparty);
        SetFlowRaw(record, "留言", record.Remark);
        SetFlowRaw(record, "流水号", record.SequenceNum);
        return true;
    }

    private static bool TryParseSpdbRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (group.Count < 3)
        {
            return false;
        }

        var startMatch = Regex.Match(group[0].Text.Trim(), @"^(?<date>\d{8})\s+(?<time>\d{6})\s+(?<account>\d+)$");
        if (!startMatch.Success)
        {
            return false;
        }

        var index = 1;
        var account = CleanPdfValue(startMatch.Groups["account"].Value);
        while (index < group.Count && Regex.IsMatch(group[index].Text.Trim(), @"^\d+$") && account.Length < 16)
        {
            account = string.Concat(account, group[index].Text.Trim());
            index++;
        }

        var beforeAmount = new List<string>();
        var serialParts = new List<string>();
        Match? amountMatch = null;
        var amountLineIndex = -1;
        for (; index < group.Count; index++)
        {
            var lineText = CleanPdfValue(group[index].Text);
            var match = Regex.Match(lineText, @"^(?:(?<before>.+?)\s+)?(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})(?:\s+(?<after>.*))?$");
            if (match.Success)
            {
                amountMatch = match;
                amountLineIndex = index;
                var before = CleanPdfValue(match.Groups["before"].Value);
                if (!string.IsNullOrWhiteSpace(before))
                {
                    beforeAmount.Add(before);
                }

                break;
            }

            if (Regex.IsMatch(lineText, @"^\d+$"))
            {
                serialParts.Add(lineText);
            }
            else
            {
                beforeAmount.Add(lineText);
            }
        }

        if (amountMatch is null || amountLineIndex < 0)
        {
            return false;
        }

        var transactionName = CollapseChineseSeparatedWords(string.Join(
            ' ',
            beforeAmount.Concat(serialParts.Count > 0 ? new[] { string.Concat(serialParts) } : Array.Empty<string>())));
        if (string.IsNullOrWhiteSpace(transactionName))
        {
            return false;
        }

        var afterAmount = CleanPdfValue(amountMatch.Groups["after"].Value);
        var afterLines = group.Skip(amountLineIndex + 1)
            .Select(item => item.Text)
            .ToList();
        var (oppositeName, oppositeAccount, summary) = SplitSpdbCounterparty(afterAmount, afterLines);
        var amount = ParseDoubleOrNull(amountMatch.Groups["amount"].Value);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = account;
        record.AccountTime = ParseDateTimeOrNull($"{startMatch.Groups["date"].Value} {startMatch.Groups["time"].Value}");
        record.ProductBrief = transactionName;
        record.ProductName = transactionName;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(amountMatch.Groups["balance"].Value);
        record.SerialNum = string.Concat(serialParts);
        record.LogNum = record.SerialNum;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.Remark = summary;
        record.TradeExplain = summary;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "交易账户", record.Account);
        SetFlowRaw(record, "交易账号", record.Account);
        SetFlowRaw(record, "交易日期", $"{startMatch.Groups["date"].Value} {startMatch.Groups["time"].Value}");
        SetFlowRaw(record, "入账日期", startMatch.Groups["date"].Value);
        SetFlowRaw(record, "交易摘要", record.ProductBrief);
        SetFlowRaw(record, "交易名称", record.ProductBrief);
        SetFlowRaw(record, "交易金额", amountMatch.Groups["amount"].Value);
        SetFlowRaw(record, "帐户余额", amountMatch.Groups["balance"].Value);
        SetFlowRaw(record, "账户余额", amountMatch.Groups["balance"].Value);
        SetFlowRaw(record, "柜员流水", record.SerialNum);
        SetFlowRaw(record, "流水号", record.SerialNum);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对手姓名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对手账号", record.OppositeAccount);
        SetFlowRaw(record, "备注", record.Remark);
        SetFlowRaw(record, "交易说明", record.TradeExplain);
        return true;
    }

    private static bool TryParseCibRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = JoinGroupText(group);
        var headMatch = Regex.Match(
            text,
            @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<accounting>\d{8}|\d{4}-\d{2}-\d{2})\s+(?<after>.+)$");
        if (!headMatch.Success)
        {
            headMatch = Regex.Match(
                text,
                @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>.*?)\s+(?<accounting>\d{8})\s+(?<after>.+)$");
        }
        if (!headMatch.Success)
        {
            return false;
        }

        var timeDigits = Regex.Replace(headMatch.Groups["time"].Value, @"\D", string.Empty);
        if (timeDigits.Length is > 0 and < 6)
        {
            return false;
        }

        var time = timeDigits.Length >= 6
            ? $"{timeDigits[..2]}:{timeDigits.Substring(2, 2)}:{timeDigits.Substring(4, 2)}"
            : string.Empty;
        var detail = headMatch.Groups["after"].Value;
        var detailMatch = Regex.Match(detail, @"^(?<summary>.+?)\s+(?<direction>[支收])\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2}|\*{3,})(?:\s+(?<tail>.*))?$");
        if (!detailMatch.Success)
        {
            return false;
        }

        var direction = CleanPdfValue(detailMatch.Groups["direction"].Value);
        var parsedAmount = ParseDoubleOrNull(detailMatch.Groups["amount"].Value);
        if (!parsedAmount.HasValue)
        {
            return false;
        }

        var signedAmount = direction == "支"
            ? 0 - Math.Abs(parsedAmount.Value)
            : Math.Abs(parsedAmount.Value);
        var balanceText = detailMatch.Groups["balance"].Value;
        var isMaskedBalance = balanceText.Contains('*', StringComparison.Ordinal);
        var tail = detailMatch.Groups["tail"].Value;
        var summary = CollapseChineseSeparatedWords(detailMatch.Groups["summary"].Value);
        var (usage, oppositeName, oppositeAccount, oppositeBank) = isMaskedBalance
            ? (string.Empty, string.Empty, string.Empty, string.Empty)
            : SplitCibTail(tail, summary);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(string.IsNullOrWhiteSpace(time)
            ? headMatch.Groups["date"].Value
            : $"{headMatch.Groups["date"].Value} {time}");
        record.ProductName = summary;
        record.ProductBrief = summary;
        record.IncomeAttribute = direction == "支" ? "支出" : "收入";
        record.TradeMoney = signedAmount;
        record.Balance = isMaskedBalance ? null : ParseDoubleOrNull(balanceText);
        record.Usage = usage;
        record.Remark = usage;
        record.TradeExplain = usage;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.OppositeBank = oppositeBank;
        if (isMaskedBalance)
        {
            record.TradePlace = CollapseChineseSeparatedWords(tail);
        }
        ApplySignedAmountColumns(record, signedAmount);

        SetFlowRaw(record, "交易日期", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? headMatch.Groups["date"].Value);
        SetFlowRaw(record, "记账日期", headMatch.Groups["accounting"].Value);
        SetFlowRaw(record, "交易种类", record.ProductBrief);
        SetFlowRaw(record, "交易金额", FormatMoney(signedAmount));
        SetFlowRaw(record, "交易后余额", balanceText);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方银行", record.OppositeBank);
        SetFlowRaw(record, "用途", record.Usage);
        SetFlowRaw(record, "备注", record.Remark);
        if (isMaskedBalance)
        {
            SetFlowRaw(record, "交易地点", record.TradePlace);
        }
        return true;
    }

    private static bool TryParseCibDetailsRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = JoinGroupText(group);
        var headMatch = Regex.Match(
            text,
            @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>\d{2}:\d{2}:\d{2})\s+(?<accounting>\d{8})\s+(?<after>.+)$");
        if (!headMatch.Success)
        {
            return false;
        }

        var detailMatch = Regex.Match(
            headMatch.Groups["after"].Value,
            @"^(?<summary>.+?)\s+(?<direction>[支收])\s+(?<amount>[+-]?\s*\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\s*\d[\d,]*\.\d{2})(?:\s+(?<tail>.*))?$");
        if (!detailMatch.Success)
        {
            return false;
        }

        var amountText = Regex.Replace(detailMatch.Groups["amount"].Value, @"\s+", string.Empty);
        var balanceText = Regex.Replace(detailMatch.Groups["balance"].Value, @"\s+", string.Empty);
        var parsedAmount = ParseDoubleOrNull(amountText);
        var balance = ParseDoubleOrNull(balanceText);
        if (!parsedAmount.HasValue || !balance.HasValue)
        {
            return false;
        }

        var direction = CleanPdfValue(detailMatch.Groups["direction"].Value);
        var signedAmount = direction == "支"
            ? 0 - Math.Abs(parsedAmount.Value)
            : Math.Abs(parsedAmount.Value);
        var summary = CollapseChineseSeparatedWords(detailMatch.Groups["summary"].Value);
        var (tradePlace, oppositeName, oppositeAccount, oppositeBank) = SplitCibDetailsTail(
            detailMatch.Groups["tail"].Value);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(
            $"{headMatch.Groups["date"].Value} {headMatch.Groups["time"].Value}");
        record.ProductName = summary;
        record.ProductBrief = summary;
        record.IncomeAttribute = direction == "支" ? "支出" : "收入";
        record.TradeMoney = signedAmount;
        record.Balance = balance;
        record.TradePlace = tradePlace;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.OppositeBank = oppositeBank;
        ApplySignedAmountColumns(record, signedAmount);

        SetFlowRaw(record, "交易日期", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? headMatch.Groups["date"].Value);
        SetFlowRaw(record, "记账日期", headMatch.Groups["accounting"].Value);
        SetFlowRaw(record, "交易种类", record.ProductBrief);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "支/收", direction);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "交易地点", record.TradePlace);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方银行", record.OppositeBank);
        return true;
    }

    private static bool TryParsePsbcRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (group.Count < 3)
        {
            return false;
        }

        var date = CleanPdfValue(group[0].Text);
        var time = CleanPdfValue(group[1].Text);
        var detail = JoinGroupText(group.Skip(2));
        var match = Regex.Match(detail, @"^(?<sub>\S+)\s+(?<store>\S+)\s+(?<currency>\S+)\s+(?<cash>\S+)\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})\s+(?<tail>.+)$");
        if (!match.Success)
        {
            return false;
        }

        var tailTokens = SplitWords(match.Groups["tail"].Value).ToList();
        var accountIndex = FindFirstCounterpartyAccountIndex(tailTokens);
        var oppositeName = string.Empty;
        var oppositeAccount = string.Empty;
        var summary = string.Empty;
        var channel = string.Empty;
        var externalSerial = string.Empty;
        if (accountIndex >= 0)
        {
            oppositeName = CollapseChineseSeparatedWords(string.Join(' ', tailTokens.Take(accountIndex)));
            oppositeAccount = CleanPdfValue(tailTokens[accountIndex]);
            var afterAccount = tailTokens.Skip(accountIndex + 1).ToList();
            summary = afterAccount.Count > 0 ? CleanPdfValue(afterAccount[0]) : string.Empty;
            channel = afterAccount.Count > 1 ? CleanPdfValue(afterAccount[1]) : string.Empty;
            externalSerial = CleanPdfValue(string.Join(' ', afterAccount.Skip(2)));
        }
        else
        {
            summary = CollapseChineseSeparatedWords(string.Join(' ', tailTokens));
        }

        var amount = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.CardNo, user.AccountNo);
        record.AccountNum = CleanPdfValue(match.Groups["sub"].Value);
        record.ProductType = CleanPdfValue(match.Groups["store"].Value);
        record.Currency = CleanPdfValue(match.Groups["currency"].Value);
        record.CashCheck = CleanPdfValue(match.Groups["cash"].Value);
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.TradeChannel = channel;
        record.Remark = summary;
        record.TradeExplain = summary;
        record.SerialNum = externalSerial;
        record.VoucherNum = externalSerial;
        record.ReceiptNum = externalSerial;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "交易日期", $"{date} {time}");
        SetFlowRaw(record, "交易类型", record.ProductBrief);
        SetFlowRaw(record, "交易币种", record.Currency);
        SetFlowRaw(record, "交易金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "账户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "对手方户名", record.OppositeUsername);
        SetFlowRaw(record, "对手方账户", record.OppositeAccount);
        SetFlowRaw(record, "对手方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "摘要", record.Remark);
        SetFlowRaw(record, "附言", record.Remark);
        SetFlowRaw(record, "交易渠道", record.TradeChannel);
        SetFlowRaw(record, "交易方式", record.TradeChannel);
        SetFlowRaw(record, "钞汇", record.CashCheck);
        SetFlowRaw(record, "外部系统流水", record.SerialNum);
        return true;
    }

    private static bool TryParseCiticPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var dateCell = GetPositionedCell(row, "Date");
        var dateMatch = Regex.Match(dateCell, @"\d{8}");
        var date = dateMatch.Success ? dateMatch.Value : string.Empty;
        var creditText = GetPositionedCell(row, "Credit");
        var debitText = GetPositionedCell(row, "Debit");
        var balanceText = GetPositionedCell(row, "Balance");
        var credit = ParseCiticPositionedMoney(creditText);
        var debit = ParseCiticPositionedMoney(debitText);
        var balance = ParseCiticPositionedMoney(balanceText);
        if (!Regex.IsMatch(date, @"^\d{8}$")
            || balance is null
            || (credit is null && debit is null))
        {
            return false;
        }

        var summary = GetPositionedCell(row, "Summary");
        var atmIndex = summary.IndexOf("ATM", StringComparison.OrdinalIgnoreCase);
        if (atmIndex >= 0)
        {
            summary = $"ATM {summary.Remove(atmIndex, 3).Trim()}";
        }

        var amount = credit.HasValue ? Math.Abs(credit.Value) : -Math.Abs(debit!.Value);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(date);
        record.Currency = FirstNotBlank(user.Currency, "RMB");
        record.TradeMoney = amount;
        record.Balance = balance;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.OppositeAccount = GetPositionedCell(row, "OppositeAccount");
        record.OppositeUsername = GetPositionedCell(row, "OppositeName");
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "账号", record.Account);
        SetFlowRaw(record, "交易日期", date);
        SetFlowRaw(record, "收入金额", creditText);
        SetFlowRaw(record, "支出金额", debitText);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "交易摘要", record.ProductBrief);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        return true;
    }

    private static double? ParseCiticPositionedMoney(string value)
    {
        var match = Regex.Match(CleanPdfValue(value), @"[+-]?\d[\d,]*\.\d{2}");
        return match.Success ? ParseDoubleOrNull(match.Value) : null;
    }

    private static bool TryParseCiticRecord(
        PdfTextLine line,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = CleanPdfValue(line.Text);
        var match = Regex.Match(text, @"^(?<date>\d{8})\s+(?<currency>[A-Za-z]+)\s+(?<amount>\d[\d,]*\.\d{2})\s+(?<balanceCurrency>[A-Za-z]+)\s+(?<balance>\d[\d,]*\.\d{2})\s+(?<summary>\S+)(?:\s+(?<rest>.*))?$");
        if (!match.Success)
        {
            return false;
        }

        var restTokens = SplitWords(match.Groups["rest"].Value).ToList();
        var oppositeAccount = restTokens.Count > 0 && IsCounterpartyAccountToken(restTokens[0])
            ? CleanPdfValue(restTokens[0])
            : string.Empty;
        var oppositeName = oppositeAccount.Length > 0
            ? CollapseChineseSeparatedWords(string.Join(' ', restTokens.Skip(1)))
            : CollapseChineseSeparatedWords(string.Join(' ', restTokens));

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(match.Groups["date"].Value);
        record.Currency = CleanPdfValue(match.Groups["currency"].Value);
        record.TradeMoney = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.ProductBrief = CleanPdfValue(match.Groups["summary"].Value);
        record.ProductName = record.ProductBrief;
        record.OppositeAccount = oppositeAccount;
        record.OppositeUsername = oppositeName;

        SetFlowRaw(record, "账号", record.Account);
        SetFlowRaw(record, "交易日期", match.Groups["date"].Value);
        SetFlowRaw(record, "账户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "交易摘要", record.ProductBrief);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        return true;
    }

    private static bool TryParseEverbrightRecord(
        PdfTextLine line,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = CleanPdfValue(line.Text);
        var match = Regex.Match(text, @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})\s+(?<tail>.+)$");
        if (!match.Success)
        {
            return false;
        }

        var (oppositeName, oppositeAccount, summary) = SplitEverbrightTail(match.Groups["tail"].Value);
        var amount = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.CardNo, user.AccountNo);
        record.AccountTime = ParseDateTimeOrNull(match.Groups["date"].Value);
        record.TradeMoney = amount.HasValue ? Math.Abs(amount.Value) : null;
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.Remark = summary;
        record.TradeExplain = summary;

        SetFlowRaw(record, "卡号", record.Account);
        SetFlowRaw(record, "交易日期", match.Groups["date"].Value);
        SetFlowRaw(record, "交易金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "账户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "对手信息", $"{record.OppositeUsername} {record.OppositeAccount}".Trim());
        SetFlowRaw(record, "对方名称", record.OppositeUsername);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "交易摘要", record.ProductBrief);
        return true;
    }

    private static bool TryParseCgbRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (group.Count == 0)
        {
            return false;
        }

        var dateTimeText = string.Empty;
        var currencyText = string.Empty;
        var amountText = string.Empty;
        var balanceText = string.Empty;
        var tailSegments = new List<string>();

        var fullLineMatch = Regex.Match(CleanPdfValue(group[0].Text), @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>\d{2}:\d{2}:\d{2})\s+(?<currency>\S+)\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})(?:\s+(?<tail>.*))?$");
        if (fullLineMatch.Success)
        {
            dateTimeText = $"{fullLineMatch.Groups["date"].Value} {fullLineMatch.Groups["time"].Value}";
            currencyText = fullLineMatch.Groups["currency"].Value;
            amountText = fullLineMatch.Groups["amount"].Value;
            balanceText = fullLineMatch.Groups["balance"].Value;
            var inlineTail = CleanPdfValue(fullLineMatch.Groups["tail"].Value);
            if (!string.IsNullOrWhiteSpace(inlineTail))
            {
                tailSegments.Add(inlineTail);
            }

            tailSegments.AddRange(group.Skip(1).Select(item => item.Text));
        }
        else
        {
            if (group.Count < 2)
            {
                return false;
            }

            var startMatch = Regex.Match(CleanPdfValue(group[0].Text), @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>\d{2}:\d{2}:?)$");
            if (!startMatch.Success)
            {
                return false;
            }

            var detailMatch = Regex.Match(CleanPdfValue(group[1].Text), @"^(?<second>\d{2})\s+(?<currency>\S+)\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})(?:\s+(?<tail>.*))?$");
            if (!detailMatch.Success)
            {
                return false;
            }

            dateTimeText = $"{startMatch.Groups["date"].Value} {startMatch.Groups["time"].Value}{detailMatch.Groups["second"].Value}";
            currencyText = detailMatch.Groups["currency"].Value;
            amountText = detailMatch.Groups["amount"].Value;
            balanceText = detailMatch.Groups["balance"].Value;
            var inlineTail = CleanPdfValue(detailMatch.Groups["tail"].Value);
            if (!string.IsNullOrWhiteSpace(inlineTail))
            {
                tailSegments.Add(inlineTail);
            }

            tailSegments.AddRange(group.Skip(2).Select(item => item.Text));
        }

        var (oppositeName, oppositeAccount, merchantName, summary, remark) = SplitCgbTail(tailSegments);
        var amount = ParseDoubleOrNull(amountText);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.Currency = CleanPdfValue(currencyText);
        record.AccountTime = ParseDateTimeOrNull(dateTimeText);
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(balanceText);
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.SubAccountNum = merchantName;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.TradeChannel = summary;
        record.Remark = remark;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "交易日期", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? dateTimeText);
        SetFlowRaw(record, "币种", record.Currency);
        SetFlowRaw(record, "发生额", amountText);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "活期余额", balanceText);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "对手户名", record.OppositeUsername);
        SetFlowRaw(record, "对方姓名", record.OppositeUsername);
        SetFlowRaw(record, "对手账号", record.OppositeAccount);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "商户名称", record.SubAccountNum);
        SetFlowRaw(record, "分户序号", record.SubAccountNum);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "交易渠道", record.TradeChannel);
        SetFlowRaw(record, "附言", record.Remark);
        return true;
    }

    private static bool TryParseHuaxiaRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var text = JoinGroupText(group);
        var match = Regex.Match(text, @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<summary>.+?)\s+(?<amount>[+-]?\d[\d,]*\.\d{2})\s+(?<balance>[+-]?\d[\d,]*\.\d{2})(?:\s+(?<tail>.*))?$");
        if (!match.Success)
        {
            return false;
        }

        var (tradeUnit, oppositeName, oppositeAccount, oppositeBank, remark) = SplitHuaxiaTail(match.Groups["tail"].Value);
        var amount = ParseDoubleOrNull(match.Groups["amount"].Value);
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull(match.Groups["date"].Value);
        record.ProductBrief = CollapseChineseSeparatedWords(match.Groups["summary"].Value);
        record.ProductName = record.ProductBrief;
        record.TradeMoney = amount;
        record.Balance = ParseDoubleOrNull(match.Groups["balance"].Value);
        record.TradePlace = tradeUnit;
        record.NetNum = tradeUnit;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        record.OppositeBank = oppositeBank;
        record.Remark = remark;
        ApplySignedAmountColumns(record, amount);

        SetFlowRaw(record, "记账日期", match.Groups["date"].Value);
        SetFlowRaw(record, "交易日期", match.Groups["date"].Value);
        SetFlowRaw(record, "摘要", record.ProductBrief);
        SetFlowRaw(record, "交易金额", match.Groups["amount"].Value);
        SetFlowRaw(record, "余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "账户余额", match.Groups["balance"].Value);
        SetFlowRaw(record, "交易机构", record.TradePlace);
        SetFlowRaw(record, "对方姓名", record.OppositeUsername);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "对方卡/账号", record.OppositeAccount);
        SetFlowRaw(record, "对方账号", record.OppositeAccount);
        SetFlowRaw(record, "对方开户行", record.OppositeBank);
        SetFlowRaw(record, "附言", record.Remark);
        return true;
    }

    private static IReadOnlyList<PdfPositionedRow> BuildWechatPositionedRows(IReadOnlyList<PdfTextWord> words)
    {
        // WeChat puts a transaction order and the matching date/time on separate vertical
        // lines. Midpoint bands split those cells between adjacent rows, so each row must
        // begin at its order-number anchor and extend to the next anchor.
        var merchantOrderBoundary = ResolveWechatMerchantOrderBoundary(words);
        return BuildPositionedRowsWithTopLead(
            SplitWechatWordsAtColumnBoundaries(words, merchantOrderBoundary),
            CreateWechatPersonalColumns(merchantOrderBoundary),
            IsWechatPositionedHeaderWord,
            IsWechatPositionedFooterWord,
            @"^\d{16,}",
            148d,
            0d,
            2d,
            IsWechatPositionedRowStart,
            JoinWechatPositionedCellWords,
            CleanWechatPositionedWordText);
    }

    private static double ResolveWechatMerchantOrderBoundary(IReadOnlyList<PdfTextWord> words)
    {
        // The Microsoft Print to PDF variant uses a table that is about 12 points wider
        // than the original WeChat statement. Only move the final boundary when a page
        // contains both matching headers; PDFs without this signature retain the proven
        // 468-point boundary used by existing imports.
        foreach (var pageWords in words.GroupBy(word => word.PageNumber).OrderBy(group => group.Key))
        {
            var counterpartyHeader = pageWords.FirstOrDefault(word =>
                string.Equals(CleanPdfValue(word.Text), "交易对方", StringComparison.Ordinal));
            var merchantHeader = pageWords.FirstOrDefault(word =>
                string.Equals(CleanPdfValue(word.Text), "商户单号", StringComparison.Ordinal));
            if (counterpartyHeader is null
                || merchantHeader is null
                || merchantHeader.Left <= counterpartyHeader.Right)
            {
                continue;
            }

            if (counterpartyHeader.Right <= DefaultWechatMerchantOrderBoundary + 1d)
            {
                return DefaultWechatMerchantOrderBoundary;
            }

            var characterWidth = (counterpartyHeader.Right - counterpartyHeader.Left) / 4d;
            var inferredBoundary = counterpartyHeader.Right
                + Math.Clamp(characterWidth * 0.2d, 1.5d, 3d);
            if (inferredBoundary > DefaultWechatMerchantOrderBoundary + 1d
                && inferredBoundary < merchantHeader.Left - 1d
                && inferredBoundary <= 490d)
            {
                return inferredBoundary;
            }
        }

        return DefaultWechatMerchantOrderBoundary;
    }

    private static IReadOnlyList<PdfTextWord> SplitWechatWordsAtColumnBoundaries(
        IReadOnlyList<PdfTextWord> words,
        double merchantOrderBoundary)
    {
        // Only this boundary is affected by WeChat's overlapping counterparty and
        // merchant-order text objects. Splitting the order/time boundary would damage
        // order numbers because the source embeds the date in the same PDF word.
        var boundaries = new[] { merchantOrderBoundary };
        var splitWords = new List<PdfTextWord>(words.Count);

        foreach (var word in words)
        {
            var width = word.Right - word.Left;
            if (word.Text.Length < 2 || width <= 0)
            {
                splitWords.Add(word);
                continue;
            }

            // Some WeChat merchant-consumption rows are emitted as a single PDF word:
            // "交易对方" immediately followed by its numeric merchant order.  Chinese and
            // Latin/digit glyphs do not have a uniform width, so a proportional coordinate
            // split can put the first merchant digits (for example, "87") into the
            // counterparty.  When the word itself contains the unambiguous order boundary,
            // prefer that semantic split and place the two pieces on their respective sides
            // of the only affected column boundary.
            var crossesMerchantBoundary = boundaries.Any(boundary => boundary > word.Left && boundary < word.Right);
            var embeddedMerchantStart = crossesMerchantBoundary
                ? FindEmbeddedWechatMerchantOrderStart(word.Text)
                : -1;
            if (embeddedMerchantStart > 0)
            {
                splitWords.Add(word with
                {
                    Text = word.Text[..embeddedMerchantStart],
                    Right = merchantOrderBoundary
                });
                splitWords.Add(word with
                {
                    Text = word.Text[embeddedMerchantStart..],
                    Left = merchantOrderBoundary
                });
                continue;
            }

            var splitIndexes = boundaries
                .Where(boundary => boundary > word.Left && boundary < word.Right)
                .Select(boundary => (int)Math.Round(
                    (boundary - word.Left) / width * word.Text.Length,
                    MidpointRounding.AwayFromZero))
                .Where(index => index > 0 && index < word.Text.Length)
                .Distinct()
                .OrderBy(index => index)
                .ToList();
            if (splitIndexes.Count == 0)
            {
                splitWords.Add(word);
                continue;
            }

            var startIndex = 0;
            foreach (var endIndex in splitIndexes.Append(word.Text.Length))
            {
                var segmentLeft = word.Left + width * startIndex / word.Text.Length;
                var segmentRight = word.Left + width * endIndex / word.Text.Length;
                splitWords.Add(word with
                {
                    Text = word.Text[startIndex..endIndex],
                    Left = segmentLeft,
                    Right = segmentRight
                });
                startIndex = endIndex;
            }
        }

        return splitWords;
    }

    private static string JoinWechatPositionedCellWords(IEnumerable<PdfTextWord> words)
    {
        const double lineTolerance = 2d;
        var lines = new List<List<PdfTextWord>>();
        // Punctuation glyphs such as Chinese full stops share a baseline with the
        // surrounding text but have a much lower glyph top. Grouping by Top moves
        // them to the end of a wrapped cell; Bottom is stable for the visual line.
        foreach (var word in words.OrderBy(item => item.Bottom).ThenBy(item => item.Left))
        {
            if (lines.Count == 0 || Math.Abs(lines[^1].Average(item => item.Bottom) - word.Bottom) > lineTolerance)
            {
                lines.Add([word]);
            }
            else
            {
                lines[^1].Add(word);
            }
        }

        return CleanPdfValue(string.Concat(lines.Select(line =>
            NormalizeWechatInlineSeparators(string.Concat(
                line.OrderBy(item => item.Left).Select(item => item.Text))))));
    }

    private static string NormalizeWechatInlineSeparators(string value)
    {
        // PdfPig exposes spaces around WeChat's semantic pipe separator through
        // content-order text, but GetWords() drops them. Restore only this explicit
        // separator instead of inserting spaces between every positioned word.
        return value.Contains('|', StringComparison.Ordinal)
            ? Regex.Replace(value, @"\s*\|\s*", " | ")
            : value;
    }

    private static string CleanWechatPositionedWordText(string value)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length is 1 or 2 && text.All(character => character is '-' or '‐' or '‑' or '‒' or '–' or '—' or '−'))
        {
            return text;
        }

        return CleanPdfValue(value);
    }

    private static bool IsWechatPositionedRowStart(
        PdfTextWord candidate,
        IReadOnlyList<PdfTextWord> pageWords)
    {
        if (candidate.Left >= 148d || !Regex.IsMatch(CleanPdfValue(candidate.Text), @"^\d{16,}"))
        {
            return false;
        }

        // Wrapped numeric fragments in the order-number column are continuations, not
        // new rows. A real row begins level with both its direction and amount cells.
        const double verticalTolerance = 3.5d;
        var hasDirection = pageWords.Any(word =>
            Math.Abs(word.Top - candidate.Top) <= verticalTolerance
            && GetHorizontalCenter(word) >= 256d
            && GetHorizontalCenter(word) < 318d
            && IsWechatDirectionToken(CleanPdfValue(word.Text)));
        var hasAmount = pageWords.Any(word =>
            Math.Abs(word.Top - candidate.Top) <= verticalTolerance
            && GetHorizontalCenter(word) >= 370d
            && GetHorizontalCenter(word) < 418d
            && ParseDoubleOrNull(CleanPdfValue(word.Text)).HasValue);
        return hasDirection && hasAmount;
    }

    private static void AddWechatPositionedRowWarning(
        PdfImportResult result,
        IReadOnlyList<PdfPositionedRow> failedRows)
    {
        if (failedRows.Count == 0)
        {
            return;
        }

        var samples = string.Join(
            "；",
            failedRows.Take(5).Select(row => $"第 {row.PageNumber} 页（Y={row.Top:0.0}）"));
        result.Issues.Add(new PdfImportIssue
        {
            Severity = PdfImportIssueSeverity.Warning,
            PageNumber = failedRows[0].PageNumber,
            Message = $"微信 PDF 有 {failedRows.Count} 条表格记录缺少交易单号、时间、类型、收支或金额，未导入。{samples}",
            RawText = string.Join(Environment.NewLine, failedRows.Take(5).Select(DescribeWechatPositionedRow))
        });
    }

    private static void AddWechatUnresolvedDirectionIssues(PdfImportResult result)
    {
        var unresolved = result.FlowRecords
            .Where(record => record.ExtraFields.TryGetValue(WechatPdfDirectionRuleCatalog.UnresolvedDirectionField, out _))
            .ToList();
        foreach (var record in unresolved)
        {
            var pageNumber = record.ExtraFields.TryGetValue(WechatPdfDirectionRuleCatalog.UnresolvedDirectionField, out var pageText)
                && int.TryParse(pageText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page)
                    ? (int?)page
                    : null;
            var sourceDirection = FirstNotBlank(
                record["收/支/其他"],
                record["收支其他"],
                record["收支其它"]);
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Warning,
                PageNumber = pageNumber,
                LineNumber = record.Index,
                Message = $"预览第 {record.Index} 行无法确认收支方向，请在流水明细的“收支”列手动选择收入或支出。",
                RawText = $"交易类型：{record.ProductBrief}；原分类：{sourceDirection}；金额：{record["金额"]}"
            });
        }
    }

    private static string DescribeWechatPositionedRow(PdfPositionedRow row)
    {
        return string.Join(
            " | ",
            row.Cells.OrderBy(item => item.Key).Select(item => $"{item.Key}={item.Value}"));
    }

    private static bool IsWechatPositionedHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易单号" or "交易时间" or "交易类型" or "收/支/其他" or "交易方式" or "金额(元)" or "交易对方" or "商户单号";
    }

    private static bool IsWechatPositionedFooterWord(string value)
    {
        var text = CleanPdfValue(value);
        // The legal notice on the final page starts immediately after the final table row.
        // Treat its label as the table footer so it cannot be appended to that row.
        if (text is "\u8bf4\u660e\uff1a" or "\u8bf4\u660e:")
        {
            return true;
        }

        return Regex.IsMatch(text, @"^第\d+页")
            || Regex.IsMatch(text, @"^共\d+页")
            || text.StartsWith("温馨提示", StringComparison.Ordinal)
            || text.StartsWith("本证明", StringComparison.Ordinal)
            || text.StartsWith("微信支付交易明细证明", StringComparison.Ordinal);
    }

    private static bool TryParseWechatPositionedRecord(
        PdfPositionedRow row,
        Bank bank,
        BankUser user,
        WechatPdfDirectionRuleSet directionRules,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var tradeOrder = ParseWechatPositionedTradeOrder(GetPositionedCell(row, "TradeOrder"));
        var rowText = string.Concat(
            GetPositionedCell(row, "TradeOrder"),
            GetPositionedCell(row, "TradeTime"),
            GetPositionedCell(row, "TradeType"),
            GetPositionedCell(row, "Direction"),
            GetPositionedCell(row, "PaymentMethod"),
            GetPositionedCell(row, "Amount"));
        var accountTime = ParseWechatPositionedDateTime(rowText);
        var tradeType = CollapseChineseSeparatedWords(GetPositionedCell(row, "TradeType"));
        var sourceDirection = Regex.Match(CleanPdfValue(GetPositionedCell(row, "Direction")), @"收入|支出|其他|其它|不计收支").Value;
        var directionResolved = TryResolveWechatMoneyDirection(directionRules, tradeType, sourceDirection, out var direction);
        var paymentMethod = CollapseChineseSeparatedWords(GetPositionedCell(row, "PaymentMethod"));
        var amountText = GetPositionedCell(row, "Amount");
        var amount = ParseDoubleOrNull(amountText);

        if (string.IsNullOrWhiteSpace(tradeOrder)
            || !accountTime.HasValue
            || string.IsNullOrWhiteSpace(sourceDirection)
            || !amount.HasValue)
        {
            return false;
        }

        var signedAmount = directionResolved ? ApplyPaymentDirection(amount, direction) : null;
        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.SerialNum = tradeOrder;
        record.AccountTime = accountTime;
        record.ProductBrief = tradeType;
        record.ProductName = tradeType;
        record.CashCheck = paymentMethod;
        record.TradeChannel = paymentMethod;
        record.TradeMoney = signedAmount;
        record.OppositeUsername = CleanPdfValue(GetPositionedCell(row, "Counterparty"));
        record.MerchantName = CleanPdfValue(GetPositionedCell(row, "MerchantOrder"));
        ApplySignedAmountColumns(record, signedAmount);
        // Keep the exact PDF 收/支/其他 classification for the flow-detail column.
        // IncomeFlag separately retains its resolved binary direction.
        record.IncomeAttribute = sourceDirection;
        record.IncomeFlag = directionResolved ? direction : string.Empty;
        if (!directionResolved)
        {
            record.ExtraFields[WechatPdfDirectionRuleCatalog.UnresolvedDirectionField] = row.PageNumber.ToString(CultureInfo.InvariantCulture);
            record.ExtraFields[WechatPdfDirectionRuleCatalog.UnresolvedAmountField] = amount.Value.ToString("R", CultureInfo.InvariantCulture);
        }

        SetFlowRaw(record, "交易单号", record.SerialNum);
        SetFlowRaw(record, "流水号", record.SerialNum);
        SetFlowRaw(record, "交易时间", accountTime.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        SetFlowRaw(record, "交易类型", record.ProductBrief);
        SetFlowRaw(record, "收/支/其他", sourceDirection);
        SetFlowRaw(record, "收支其他", sourceDirection);
        SetFlowRaw(record, "收支其它", sourceDirection);
        SetFlowRaw(record, "收入支出其他", sourceDirection);
        SetFlowRaw(record, "收入支出", record.IncomeFlag);
        SetFlowRaw(record, "交易方式", record.CashCheck);
        SetFlowRaw(record, "金额", amountText);
        SetFlowRaw(record, "交易对方", record.OppositeUsername);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "商户单号", record.MerchantName);
        return true;
    }

    private static IEnumerable<FlowRecord> ParsePsbcPositionedRecords(
        Bank bank,
        BankUser user,
        IReadOnlyList<PdfTextWord> words)
    {
        foreach (var pageWords in words.GroupBy(word => word.PageNumber).OrderBy(group => group.Key))
        {
            var ordered = pageWords
                .OrderBy(word => word.Top)
                .ThenBy(word => word.Left)
                .ToList();
            var starts = ordered
                .Where(word => word.Left < 85d && Regex.IsMatch(CleanPdfValue(word.Text), @"^\d{4}-\d{2}-\d{2}$"))
                .OrderBy(word => word.Top)
                .ToList();

            for (var index = 0; index < starts.Count; index++)
            {
                var start = starts[index];
                var nextStartTop = index + 1 < starts.Count ? starts[index + 1].Top : double.MaxValue;
                var endTop = Math.Min(nextStartTop, start.Top + 29d);
                var rowWords = ordered
                    .Where(word => word.Top >= start.Top - 2d && word.Top < endTop - 1d)
                    .ToList();
                if (TryParsePsbcPositionedRecord(rowWords, bank, user, out var record))
                {
                    yield return record;
                }
            }
        }
    }

    private static bool TryParsePsbcPositionedRecord(
        IReadOnlyList<PdfTextWord> words,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        string Cell(double left, double right, bool concatenate = false)
        {
            var values = words
                // This statement's embedded Chinese fonts report inflated right
                // bounds (sometimes beyond the page width). Left is stable and
                // matches the printed column starts, so do not use the center.
                .Where(word => word.Left >= left && word.Left < right)
                .OrderBy(word => word.Top)
                .ThenBy(word => word.Left)
                .Select(word => CleanPdfValue(word.Text))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();
            return CleanPdfValue(string.Join(concatenate ? string.Empty : " ", values));
        }

        var date = Cell(0d, 85d).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(value => Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}$")) ?? string.Empty;
        var time = Cell(0d, 85d).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(value => Regex.IsMatch(value, @"^\d{2}:\d{2}:\d{2}$")) ?? string.Empty;
        var amountText = Cell(235d, 290d, concatenate: true);
        var balanceText = Cell(290d, 355d, concatenate: true);
        var amount = ParseDoubleOrNull(amountText);
        var balance = ParseDoubleOrNull(balanceText);
        if (date.Length == 0 || time.Length == 0 || !amount.HasValue || !balance.HasValue)
        {
            return false;
        }

        var oppositeName = CollapseChineseSeparatedWords(Cell(355d, 485d));
        var oppositeAccount = Cell(485d, 580d, concatenate: true);
        var summary = CollapseChineseSeparatedWords(Cell(580d, 640d));
        var channel = CollapseChineseSeparatedWords(Cell(640d, 720d));
        var externalSerial = Cell(720d, double.MaxValue, concatenate: true);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.CardNo, user.AccountNo);
        record.AccountNum = Cell(85d, 115d, concatenate: true);
        record.ProductType = CollapseChineseSeparatedWords(Cell(115d, 165d));
        record.Currency = CollapseChineseSeparatedWords(Cell(165d, 210d));
        record.CashCheck = CollapseChineseSeparatedWords(Cell(210d, 235d));
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.TradeMoney = amount.Value;
        record.Balance = balance.Value;
        record.ProductBrief = summary;
        record.ProductName = summary;
        record.TradeChannel = channel;
        record.Remark = summary;
        record.TradeExplain = summary;
        record.SerialNum = externalSerial;
        record.VoucherNum = externalSerial;
        record.ReceiptNum = externalSerial;
        record.OppositeUsername = oppositeName;
        record.OppositeAccount = oppositeAccount;
        ApplySignedAmountColumns(record, amount.Value);

        SetFlowRaw(record, "交易日期", $"{date} {time}");
        SetFlowRaw(record, "交易类型", summary);
        SetFlowRaw(record, "交易币种", record.Currency);
        SetFlowRaw(record, "交易金额", amountText);
        SetFlowRaw(record, "账户余额", balanceText);
        SetFlowRaw(record, "对手方户名", oppositeName);
        SetFlowRaw(record, "对手方账户", oppositeAccount);
        SetFlowRaw(record, "对手方账号", oppositeAccount);
        SetFlowRaw(record, "对方户名", oppositeName);
        SetFlowRaw(record, "对方账号", oppositeAccount);
        SetFlowRaw(record, "摘要", summary);
        SetFlowRaw(record, "附言", summary);
        SetFlowRaw(record, "交易渠道", channel);
        SetFlowRaw(record, "交易方式", channel);
        SetFlowRaw(record, "钞汇", record.CashCheck);
        SetFlowRaw(record, "外部系统流水", externalSerial);
        return true;
    }

    private static string ParseWechatPositionedTradeOrder(string value)
    {
        var text = Regex.Replace(CleanPdfValue(value), @"20\d{2}-\d{2}-\d{2}", string.Empty);
        return string.Concat(Regex.Matches(text, @"\d+").Select(match => match.Value));
    }

    private static DateTime? ParseWechatPositionedDateTime(string value)
    {
        var match = Regex.Match(CleanPdfValue(value), @"(?<date>20\d{2}-\d{2}-\d{2}).{0,80}?(?<time>\d{2}:\d{2}:\d{2})");
        return match.Success
            ? ParseDateTimeOrNull($"{match.Groups["date"].Value} {match.Groups["time"].Value}")
            : null;
    }

    private static bool TryParseWechatRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        WechatPdfDirectionRuleSet directionRules,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var lines = group.Select(item => CleanPdfValue(item.Text))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
        if (lines.Count < 5 || !Regex.IsMatch(lines[0], @"^\d{16,}$") || !Regex.IsMatch(lines[1], @"^\d+$"))
        {
            return false;
        }

        var date = lines[2];
        var time = lines[3];
        if (!Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$") || !Regex.IsMatch(time, @"^\d{2}:\d{2}:\d{2}$"))
        {
            return false;
        }

        var tokens = lines.Skip(4).SelectMany(SplitWords).ToList();
        var directionIndex = tokens.FindIndex(IsWechatDirectionToken);
        if (directionIndex <= 0)
        {
            return false;
        }

        var type = CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(directionIndex)));
        var sourceDirection = CleanPdfValue(tokens[directionIndex]);
        var directionResolved = TryResolveWechatMoneyDirection(directionRules, type, sourceDirection, out var direction);
        var afterDirection = tokens.Skip(directionIndex + 1).ToList();
        var amountIndex = afterDirection.FindIndex(item => ParseDoubleOrNull(item).HasValue);
        if (amountIndex < 0)
        {
            return false;
        }

        var paymentMethod = CollapseChineseSeparatedWords(string.Join(' ', afterDirection.Take(amountIndex)));
        var rawAmount = afterDirection[amountIndex];
        var afterAmount = afterDirection.Skip(amountIndex + 1).ToList();
        var (counterparty, merchantOrder) = SplitWechatCounterpartyAndMerchant(afterAmount);
        var parsedAmount = ParseDoubleOrNull(rawAmount);
        var signedAmount = directionResolved ? ApplyPaymentDirection(parsedAmount, direction) : null;

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.SerialNum = string.Concat(lines[0], lines[1]);
        record.AccountTime = ParseDateTimeOrNull($"{date} {time}");
        record.ProductBrief = type;
        record.ProductName = type;
        record.CashCheck = paymentMethod;
        record.TradeChannel = paymentMethod;
        record.TradeMoney = signedAmount;
        record.OppositeUsername = counterparty;
        record.MerchantName = merchantOrder;
        ApplySignedAmountColumns(record, signedAmount);
        // Keep the exact PDF 收/支/其他 classification for the flow-detail column.
        // IncomeFlag separately retains its resolved binary direction.
        record.IncomeAttribute = sourceDirection;
        record.IncomeFlag = directionResolved ? direction : string.Empty;
        if (!directionResolved)
        {
            record.ExtraFields[WechatPdfDirectionRuleCatalog.UnresolvedDirectionField] = group[0].PageNumber.ToString(CultureInfo.InvariantCulture);
            record.ExtraFields[WechatPdfDirectionRuleCatalog.UnresolvedAmountField] = parsedAmount!.Value.ToString("R", CultureInfo.InvariantCulture);
        }

        SetFlowRaw(record, "交易单号", record.SerialNum);
        SetFlowRaw(record, "流水号", record.SerialNum);
        SetFlowRaw(record, "交易时间", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? $"{date} {time}");
        SetFlowRaw(record, "交易类型", record.ProductBrief);
        SetFlowRaw(record, "收/支/其他", sourceDirection);
        SetFlowRaw(record, "收支其他", sourceDirection);
        SetFlowRaw(record, "收支其它", sourceDirection);
        SetFlowRaw(record, "收入支出其他", sourceDirection);
        SetFlowRaw(record, "收入支出", record.IncomeFlag);
        SetFlowRaw(record, "交易方式", record.CashCheck);
        SetFlowRaw(record, "金额", rawAmount);
        SetFlowRaw(record, "交易对方", record.OppositeUsername);
        SetFlowRaw(record, "对方户名", record.OppositeUsername);
        SetFlowRaw(record, "商户单号", record.MerchantName);
        return true;
    }

    private static bool TryParseAlipayRecord(
        IReadOnlyList<PdfTextLine> group,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        var lines = group.Select(item => item.Text)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();

        if (lines.Count < 5)
        {
            return TryParseSingleLineAlipayRecord(lines, bank, user, out record);
        }

        var direction = string.Empty;
        var firstRest = string.Empty;
        var cursor = 1;
        var firstMatch = AlipayDirectionRegex().Match(lines[0]);
        if (firstMatch.Success)
        {
            direction = firstMatch.Groups["direction"].Value;
            firstRest = firstMatch.Groups["rest"].Value;
        }
        else if (lines[0] == "不计" && lines.Count > 1 && lines[1] == "收支")
        {
            direction = "不计收支";
            firstRest = lines.Count > 2 ? lines[2] : string.Empty;
            cursor = 3;
        }
        else
        {
            return TryParseSingleLineAlipayRecord(lines, bank, user, out record);
        }

        var dateIndex = FindAlipayDateLineIndex(lines);
        if (dateIndex < 0 || dateIndex + 1 >= lines.Count)
        {
            return TryParseSingleLineAlipayRecord(lines, bank, user, out record);
        }

        var amountIndex = FindAlipayAmountLineIndex(lines, cursor - 1, dateIndex);
        if (amountIndex < 0)
        {
            return TryParseSingleLineAlipayRecord(lines, bank, user, out record);
        }

        var amountMatch = AlipayAmountAndOrderRegex().Match(lines[amountIndex]);
        if (!amountMatch.Success)
        {
            return TryParseSingleLineAlipayRecord(lines, bank, user, out record);
        }

        var (counterparty, product) = SplitAlipayCounterpartyAndProduct(firstRest, lines.Skip(cursor).Take(amountIndex - cursor));
        var paymentMethod = CleanPdfValue(amountMatch.Groups["payment"].Value);
        var orderTail = new List<string> { amountMatch.Groups["order"].Value };
        var inlineTail = CleanPdfValue(amountMatch.Groups["tail"].Value);
        if (!string.IsNullOrWhiteSpace(inlineTail))
        {
            orderTail.AddRange(SplitWords(inlineTail));
        }

        orderTail.AddRange(lines.Skip(amountIndex + 1).Take(dateIndex - amountIndex - 1).SelectMany(SplitWords));
        var (tradeOrder, merchantOrder) = SplitAlipayOrderParts(orderTail);
        var parsedAmount = ParseDoubleOrNull(amountMatch.Groups["amount"].Value);
        var signedAmount = ApplyPaymentDirection(parsedAmount, direction);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull($"{lines[dateIndex]} {lines[dateIndex + 1]}");
        record.SerialNum = tradeOrder;
        record.ProductBrief = product;
        record.ProductName = product;
        record.TradeChannel = paymentMethod;
        record.CashCheck = paymentMethod;
        record.OppositeUsername = counterparty;
        record.MerchantName = merchantOrder;
        record.TradeMoney = signedAmount;
        record.IncomeAttribute = direction;
        record.IncomeFlag = direction;
        record.Usage = direction;
        ApplySignedAmountColumns(record, signedAmount);

        if (direction == "不计收支")
        {
            record.CreditAmount = null;
            record.DebitAmount = null;
            record.IncomeAttribute = direction;
            record.IncomeFlag = direction;
        }

        SetFlowRaw(record, "商品说明", record.ProductBrief);
        SetFlowRaw(record, "交易单号", record.SerialNum);
        SetFlowRaw(record, "流水号", record.SerialNum);
        SetFlowRaw(record, "时间", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? $"{lines[dateIndex]} {lines[dateIndex + 1]}");
        SetFlowRaw(record, "交易时间", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? $"{lines[dateIndex]} {lines[dateIndex + 1]}");
        SetFlowRaw(record, "收入", direction == "收入" ? amountMatch.Groups["amount"].Value : string.Empty);
        SetFlowRaw(record, "支出", direction == "支出" ? amountMatch.Groups["amount"].Value : string.Empty);
        SetFlowRaw(record, "金额", amountMatch.Groups["amount"].Value);
        SetFlowRaw(record, "资金渠道", record.TradeChannel);
        SetFlowRaw(record, "收/付款方式", record.TradeChannel);
        SetFlowRaw(record, "交易对方", record.OppositeUsername);
        SetFlowRaw(record, "商家订单号", record.MerchantName);
        SetFlowRaw(record, "收支", direction);
        SetFlowRaw(record, "支付宝分类", direction);
        return true;
    }

    private static IReadOnlyList<PdfPositionedRow> BuildPositionedRows(
        IReadOnlyList<PdfTextWord> words,
        IReadOnlyList<PdfPositionedColumnSpec> columns,
        Func<PdfTextWord, bool> isHeaderWord,
        Func<string, bool> isFooterWord,
        string rowStartPattern,
        double rowStartLeftMax,
        double defaultHeaderBottom,
        Func<string, string>? cleanWordText = null,
        Func<IEnumerable<PdfTextWord>, string>? joinCellWords = null)
    {
        if (words.Count == 0)
        {
            return [];
        }

        var rows = new List<PdfPositionedRow>();
        foreach (var pageGroup in words.GroupBy(item => item.PageNumber).OrderBy(group => group.Key))
        {
            var pageWords = pageGroup
                .Select(item => item with { Text = (cleanWordText ?? CleanPdfValue)(item.Text) })
                .Where(item => !string.IsNullOrWhiteSpace(item.Text))
                .OrderBy(item => item.Top)
                .ThenBy(item => item.Left)
                .ToList();

            var headerBottom = Math.Max(
                defaultHeaderBottom,
                pageWords
                    .Where(isHeaderWord)
                    .Select(item => item.Bottom)
                    .DefaultIfEmpty(defaultHeaderBottom)
                    .Max()) + 0.5;
            var footerTop = pageWords
                .Where(item => item.Top > headerBottom && isFooterWord(item.Text))
                .Select(item => item.Top)
                .DefaultIfEmpty(double.MaxValue)
                .Min();
            var rowStartWords = pageWords
                .Where(item => item.Top > headerBottom
                    && item.Top < footerTop
                    && item.Left < rowStartLeftMax
                    && Regex.IsMatch(item.Text, rowStartPattern))
                .OrderBy(item => item.Top)
                .ThenBy(item => item.Left)
                .ToList();

            for (var index = 0; index < rowStartWords.Count; index++)
            {
                var currentStart = rowStartWords[index];
                var bandTop = index == 0
                    ? headerBottom
                    : (rowStartWords[index - 1].Top + currentStart.Top) / 2d;
                var bandBottom = index + 1 < rowStartWords.Count
                    ? (currentStart.Top + rowStartWords[index + 1].Top) / 2d
                    : footerTop;

                var rowWords = pageWords
                    .Where(item => item.Top >= bandTop && item.Top < bandBottom)
                    .OrderBy(item => item.Top)
                    .ThenBy(item => item.Left)
                    .ToList();
                var cells = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var column in columns)
                {
                    var columnWords = rowWords
                        .Where(item => GetHorizontalCenter(item) >= column.Left && GetHorizontalCenter(item) < column.Right)
                        .ToList();
                    var value = joinCellWords?.Invoke(columnWords) ?? JoinPositionedCellWords(columnWords);
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        cells[column.Key] = value;
                    }
                }

                rows.Add(new PdfPositionedRow(pageGroup.Key, currentStart.Top, cells));
            }
        }

        return rows;
    }

    private static bool IsCibCorporateTextRecordStart(string text)
    {
        return Regex.IsMatch(CleanPdfValue(text), @"^\d{4}-\d{2}-\d{2}\s+\d{2}:$");
    }

    private static bool IsCibCorporateTextIgnoredLine(string text)
    {
        var value = CleanPdfValue(text);
        return IsCommonIgnoredLine(value)
            || value.StartsWith("页号:", StringComparison.Ordinal)
            || value.Contains("兴业银行", StringComparison.Ordinal)
            || value.Contains("交易明细对账单", StringComparison.Ordinal)
            || value.StartsWith("打印日期:", StringComparison.Ordinal)
            || value.StartsWith("活期账号:", StringComparison.Ordinal)
            || value.StartsWith("户名:", StringComparison.Ordinal)
            || value.StartsWith("期末账户余额:", StringComparison.Ordinal)
            || value.StartsWith("交易时间 摘要", StringComparison.Ordinal)
            || value.StartsWith("本期总笔数", StringComparison.Ordinal)
            || value.StartsWith("本期总收入金额", StringComparison.Ordinal)
            || value.StartsWith("本期总支出金额", StringComparison.Ordinal)
            || value.StartsWith("重要提示", StringComparison.Ordinal)
            || value.StartsWith("elect_sign", StringComparison.Ordinal);
    }

    private static string JoinPositionedCellWords(IEnumerable<PdfTextWord> words)
    {
        return CleanPdfValue(string.Concat(words
            .OrderBy(item => item.Top)
            .ThenBy(item => item.Left)
            .Select(item => item.Text)));
    }

    private static string GetPositionedCell(PdfPositionedRow row, string key)
    {
        return row.Cells.TryGetValue(key, out var value) ? value : string.Empty;
    }

    private static bool IsSpdbCorporateHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易日期" or "Transaction" or "交易流水号" or "Teller's" or "借方" or "Debit" or "贷方" or "Credit" or "账户余额" or "Balance" or "对手机构" or "对手名称" or "摘要代码" or "备注";
    }

    private static bool IsCiticPersonalHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易日期" or "收入金额" or "支出金额" or "账户余额" or "交易摘要" or "对方账号" or "对方户名"
            or "Transaction" or "receivable" or "paid" or "balance" or "Description" or "Recipient";
    }

    private static bool IsCiticPersonalFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return value is "The" or "Please" or "Certificate" or "Verification" or "Statement"
            || value.StartsWith("声明", StringComparison.Ordinal)
            || value.StartsWith("证明用途", StringComparison.Ordinal)
            || value.StartsWith("验证码", StringComparison.Ordinal)
            || value.StartsWith("第", StringComparison.Ordinal);
    }

    private static bool IsSpdbCorporateFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return value.StartsWith("2U35CJLE", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("Page", StringComparison.Ordinal)
            || text.StartsWith("本页小计", StringComparison.Ordinal)
            || text.StartsWith("期末余额", StringComparison.Ordinal)
            || text.StartsWith("Ending", StringComparison.Ordinal);
    }

    private static bool IsCiticCorporateHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易日期" or "柜员交易号" or "摘要信息" or "对方账号" or "对方账户名称" or "动账资金分簿" or "借方发生额" or "贷方发生额" or "余额";
    }

    private static bool IsCiticCorporateFooterWord(string text)
    {
        return text.StartsWith("打印时间", StringComparison.Ordinal)
            || text.StartsWith("第", StringComparison.Ordinal)
            || text.StartsWith("中信银行", StringComparison.Ordinal);
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupCmbCorporateRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        var pendingPrefix = new List<PdfTextLine>();
        var filtered = lines
            .Where(line => !IsCmbCorporateIgnoredLine(line.Text))
            .ToList();

        for (var index = 0; index < filtered.Count; index++)
        {
            var line = filtered[index];
            var text = CleanPdfValue(line.Text);
            var nextText = index + 1 < filtered.Count ? CleanPdfValue(filtered[index + 1].Text) : string.Empty;
            if (Regex.IsMatch(text, @"^\d{8}\s+"))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [];
                if (pendingPrefix.Count > 0)
                {
                    current.AddRange(pendingPrefix);
                    pendingPrefix = [];
                }

                current.Add(line);
                continue;
            }

            if (IsCmbCorporateLeadingContinuation(text) && Regex.IsMatch(nextText, @"^\d{8}\s+"))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                    current = [];
                }

                pendingPrefix = [line];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static bool IsCmbCorporateIgnoredLine(string text)
    {
        var value = CleanPdfValue(text);
        return IsCommonIgnoredLine(value)
            || value.Contains("招商银行", StringComparison.Ordinal)
            || value.Contains("账务明细清单", StringComparison.Ordinal)
            || value.Contains("Statement Of Account", StringComparison.Ordinal)
            || value.StartsWith("开户银行:", StringComparison.Ordinal)
            || value.StartsWith("账号:", StringComparison.Ordinal)
            || value.StartsWith("账户名称:", StringComparison.Ordinal)
            || value.StartsWith("日期 业务类型", StringComparison.Ordinal)
            || value.StartsWith("Date Business Type", StringComparison.Ordinal)
            || value.StartsWith("A/C Opening Bank", StringComparison.Ordinal)
            || value.StartsWith("A/C No. Currency", StringComparison.Ordinal)
            || value.StartsWith("Account Name Last Balance", StringComparison.Ordinal)
            || value.StartsWith("\u65e5\u671fDate", StringComparison.Ordinal)
            || value.StartsWith("\u671f\u672b\u4f59\u989d", StringComparison.Ordinal)
            || value.Contains("Special Notice", StringComparison.Ordinal)
            || value.Contains("\u82e5\u6bcf\u67085\u65e5", StringComparison.Ordinal)
            || value.Contains("\u82e5\u672c\u884c\u4e8e\u53d1\u51fa", StringComparison.Ordinal)
            || value.StartsWith("If you do not receive the Statement of Account", StringComparison.Ordinal)
            || value.StartsWith("If no discrepancies are reported", StringComparison.Ordinal)
            || value.StartsWith("--------------------------------------------------------------------------------", StringComparison.Ordinal);
    }

    private static void StripCmbCorporatePageArtifacts(FlowRecord record)
    {
        record.ProductName = StripCmbCorporatePageArtifacts(record.ProductName);
        record.ProductBrief = StripCmbCorporatePageArtifacts(record.ProductBrief);
        record.Remark = StripCmbCorporatePageArtifacts(record.Remark);
        record.OppositeUsername = StripCmbCorporatePageArtifacts(record.OppositeUsername);
        record.OppositeBank = StripCmbCorporatePageArtifacts(record.OppositeBank);
        record.TradeExplain = StripCmbCorporatePageArtifacts(record.TradeExplain);

        foreach (var field in record.ExtraFields.Keys.ToArray())
        {
            record[field] = StripCmbCorporatePageArtifacts(record[field]);
        }
    }

    private static string StripCmbCorporatePageArtifacts(string value)
    {
        var cleaned = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return string.Empty;
        }

        var markers = new[]
        {
            "\u65e5\u671fDate",
            "A/C Opening Bank",
            "A/C No. Currency",
            "Special Notice",
            "If you do not receive the Statement of Account",
            "If no discrepancies are reported"
        };
        var cutoff = markers
            .Select(marker => cleaned.IndexOf(marker, StringComparison.Ordinal))
            .Where(index => index >= 0)
            .DefaultIfEmpty(cleaned.Length)
            .Min();
        return CleanPdfValue(cleaned[..cutoff]);
    }

    private static bool IsCmbCorporateLeadingContinuation(string text)
    {
        var value = CleanPdfValue(text);
        return Regex.IsMatch(value, @"^[A-Z0-9:._-]{12,}")
            || value.Contains("TX:", StringComparison.Ordinal)
            || value.Contains("实缴税", StringComparison.Ordinal);
    }

    private static IReadOnlyList<PdfTableRow> BuildBocCorporateRows(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<PdfTableRow>();
        Dictionary<int, string>? currentCells = null;
        PdfTextLine? currentStartLine = null;

        foreach (var line in lines)
        {
            var text = CleanPdfValue(line.Text);
            if (!text.StartsWith('|'))
            {
                continue;
            }

            var cells = SplitPipeTableCells(text);
            if (cells.Count < 8 || IsBocCorporateTableHeader(cells))
            {
                continue;
            }

            if (Regex.IsMatch(cells[0], @"^\d+$"))
            {
                if (currentCells is not null && currentStartLine is not null)
                {
                    result.Add(new PdfTableRow(currentStartLine.PageNumber, currentStartLine.LineNumber, string.Empty, currentCells));
                }

                currentCells = cells.Select((value, index) => new { value, index })
                    .ToDictionary(item => item.index, item => item.value);
                currentStartLine = line;
                continue;
            }

            if (currentCells is not null)
            {
                for (var index = 0; index < cells.Count; index++)
                {
                    if (!string.IsNullOrWhiteSpace(cells[index]))
                    {
                        currentCells[index] = AppendPdfCellText(currentCells.TryGetValue(index, out var oldValue) ? oldValue : string.Empty, cells[index]);
                    }
                }
            }
        }

        if (currentCells is not null && currentStartLine is not null)
        {
            result.Add(new PdfTableRow(currentStartLine.PageNumber, currentStartLine.LineNumber, string.Empty, currentCells));
        }

        return result;
    }

    private static IReadOnlyList<string> SplitPipeTableCells(string text)
    {
        var value = CleanPdfValue(text).Trim();
        if (value.StartsWith('|'))
        {
            value = value[1..];
        }

        if (value.EndsWith('|'))
        {
            value = value[..^1];
        }

        return value.Split('|')
            .Select(CleanPdfValue)
            .ToList();
    }

    private static bool IsBocCorporateTableHeader(IReadOnlyList<string> cells)
    {
        return cells.Count == 0
            || cells[0] is "序号" or "No."
            || cells.Any(item => item.Contains("借方发生额", StringComparison.Ordinal) || item.Contains("贷方发生额", StringComparison.Ordinal))
            || cells.All(item => string.IsNullOrWhiteSpace(item) || Regex.IsMatch(item, @"^-+$"));
    }

    private static string AppendPdfCellText(string current, string value)
    {
        var left = CleanPdfValue(current);
        var right = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(left))
        {
            return right;
        }

        if (string.IsNullOrWhiteSpace(right))
        {
            return left;
        }

        return CleanPdfValue(string.Concat(left, right));
    }

    private static string GetTableCell(PdfTableRow row, int index)
    {
        return row.Cells.TryGetValue(index, out var value) ? CleanPdfValue(value) : string.Empty;
    }

    private static double? ApplyCorporateDebitCredit(
        FlowRecord record,
        string debitText,
        string creditText,
        string debitColumnName,
        string creditColumnName,
        string direction = "")
    {
        var debit = ParseDoubleOrNull(debitText);
        var credit = ParseDoubleOrNull(creditText);
        double? signedAmount = null;
        if (direction.Contains("支", StringComparison.Ordinal) && debit.HasValue)
        {
            signedAmount = 0 - Math.Abs(debit.Value);
        }
        else if (direction.Contains("收", StringComparison.Ordinal) && credit.HasValue)
        {
            signedAmount = Math.Abs(credit.Value);
        }
        else if (credit.HasValue && Math.Abs(credit.Value) > 0.005)
        {
            signedAmount = Math.Abs(credit.Value);
        }
        else if (debit.HasValue && Math.Abs(debit.Value) > 0.005)
        {
            signedAmount = 0 - Math.Abs(debit.Value);
        }
        else if (credit.HasValue && !debit.HasValue)
        {
            signedAmount = Math.Abs(credit.Value);
        }
        else if (debit.HasValue && !credit.HasValue)
        {
            signedAmount = 0 - Math.Abs(debit.Value);
        }

        record.TradeMoney = signedAmount;
        ApplySignedAmountColumns(record, signedAmount);
        SetFlowRaw(record, debitColumnName, debitText);
        SetFlowRaw(record, creditColumnName, creditText);
        return signedAmount;
    }

    private static void InferSpdbCorporateMoneyDirections(IList<FlowRecord> records)
    {
        double? previousBalance = null;
        foreach (var record in records)
        {
            if (!record.TradeMoney.HasValue)
            {
                previousBalance = record.Balance ?? previousBalance;
                continue;
            }

            if (record.DebitAmount.HasValue || record.CreditAmount.HasValue)
            {
                previousBalance = record.Balance ?? previousBalance;
                continue;
            }

            var amount = Math.Abs(record.TradeMoney.Value);
            var signedAmount = amount;
            if (previousBalance.HasValue && record.Balance.HasValue)
            {
                var delta = Math.Round(record.Balance.Value - previousBalance.Value, 2, MidpointRounding.AwayFromZero);
                if (Math.Abs(Math.Abs(delta) - amount) <= 0.02)
                {
                    signedAmount = delta;
                }
            }

            record.TradeMoney = signedAmount;
            ApplySignedAmountColumns(record, signedAmount);
            SetFlowRaw(record, "借方", signedAmount < 0 ? FormatMoney(Math.Abs(signedAmount)) : string.Empty);
            SetFlowRaw(record, "贷方", signedAmount > 0 ? FormatMoney(signedAmount) : string.Empty);
            previousBalance = record.Balance ?? previousBalance;
        }
    }

    private static string ExtractSpdbCorporateFallbackAmount(
        ref string summary,
        ref string remark,
        ref string oppositeName,
        ref string oppositeBank)
    {
        var fields = new[]
        {
            ("Remark", remark),
            ("Summary", summary),
            ("OppositeName", oppositeName),
            ("OppositeBank", oppositeBank)
        };

        foreach (var (field, value) in fields)
        {
            var amount = ExtractLastMoneyToken(value);
            if (string.IsNullOrWhiteSpace(amount))
            {
                continue;
            }

            var cleaned = RemoveLastMoneyToken(value, amount);
            switch (field)
            {
                case "Remark":
                    remark = cleaned;
                    break;
                case "Summary":
                    summary = cleaned;
                    break;
                case "OppositeName":
                    oppositeName = cleaned;
                    break;
                case "OppositeBank":
                    oppositeBank = cleaned;
                    break;
            }

            return amount;
        }

        return string.Empty;
    }

    private static string SelectSpdbCorporateAmountText(string value, double? previousBalance, double? balance)
    {
        var candidates = ExtractSpdbCorporateAmountCandidates(value);
        if (candidates.Count == 0)
        {
            return string.Empty;
        }

        if (previousBalance.HasValue && balance.HasValue)
        {
            var expectedAmount = Math.Abs(Math.Round(balance.Value - previousBalance.Value, 2, MidpointRounding.AwayFromZero));
            var matched = candidates
                .Select(item => new { Text = item, Amount = ParseDoubleOrNull(item) })
                .Where(item => item.Amount.HasValue)
                .FirstOrDefault(item => Math.Abs(Math.Abs(item.Amount!.Value) - expectedAmount) <= 0.02);
            if (matched is not null)
            {
                return matched.Text;
            }
        }

        return candidates[0];
    }

    private static IReadOnlyList<string> ExtractSpdbCorporateAmountCandidates(string value)
    {
        var result = new List<string>();
        foreach (Match match in Regex.Matches(CleanPdfValue(value), @"[+\-−]?\d[\d,]*\.\d{2}"))
        {
            var text = match.Value.Replace('−', '-');
            AddSpdbCorporateAmountCandidate(result, text);

            var unsigned = text.TrimStart('+', '-');
            var sign = text.StartsWith("-", StringComparison.Ordinal) ? "-" : string.Empty;
            var decimalIndex = unsigned.LastIndexOf('.');
            var commaIndex = unsigned.LastIndexOf(',');
            if (decimalIndex < 0)
            {
                continue;
            }

            if (commaIndex <= 0 || commaIndex > decimalIndex)
            {
                AddSpdbCorporateUnseparatedAmountCandidates(result, sign, unsigned);
                continue;
            }

            var beforeLastComma = unsigned[..commaIndex];
            if (beforeLastComma.Contains(",", StringComparison.Ordinal) || beforeLastComma.Length <= 3)
            {
                AddSpdbCorporateUnseparatedAmountCandidates(result, sign, unsigned);
                continue;
            }

            var afterLastComma = unsigned[commaIndex..];
            for (var length = 1; length <= 3 && length <= beforeLastComma.Length; length++)
            {
                var prefix = beforeLastComma[^length..].TrimStart('0');
                if (string.IsNullOrWhiteSpace(prefix))
                {
                    continue;
                }

                AddSpdbCorporateAmountCandidate(result, string.Concat(sign, prefix, afterLastComma));
            }
        }

        return result;
    }

    private static void AddSpdbCorporateUnseparatedAmountCandidates(ICollection<string> result, string sign, string unsigned)
    {
        if (unsigned.Contains(",", StringComparison.Ordinal))
        {
            return;
        }

        var decimalIndex = unsigned.LastIndexOf('.');
        if (decimalIndex <= 0)
        {
            return;
        }

        var integerPart = unsigned[..decimalIndex];
        if (integerPart.Length <= 4)
        {
            return;
        }

        var decimalPart = unsigned[decimalIndex..];
        for (var length = 1; length <= 8 && length <= integerPart.Length; length++)
        {
            var prefix = integerPart[^length..].TrimStart('0');
            if (string.IsNullOrWhiteSpace(prefix))
            {
                continue;
            }

            AddSpdbCorporateAmountCandidate(result, string.Concat(sign, prefix, decimalPart));
        }
    }

    private static void AddSpdbCorporateAmountCandidate(ICollection<string> result, string value)
    {
        var text = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(text) || result.Contains(text))
        {
            return;
        }

        result.Add(text);
    }

    private static string ExtractLastMoneyToken(string value)
    {
        var matches = Regex.Matches(CleanPdfValue(value), @"[+\-−]?\d[\d,]*\.\d{2}");
        return matches.Count == 0 ? string.Empty : matches[^1].Value.Replace('−', '-');
    }

    private static string RemoveLastMoneyToken(string value, string amountText)
    {
        var text = CleanPdfValue(value);
        var index = text.LastIndexOf(amountText, StringComparison.Ordinal);
        if (index < 0 && amountText.Contains('-', StringComparison.Ordinal))
        {
            index = text.LastIndexOf(amountText.Replace('-', '−'), StringComparison.Ordinal);
        }

        return index < 0
            ? text
            : CleanPdfValue(text.Remove(index, amountText.Length));
    }

    private static string NormalizeCurrencyText(string value)
    {
        var text = CleanPdfValue(value);
        if (text.Contains("人民币", StringComparison.Ordinal) || text.Contains("CNY", StringComparison.OrdinalIgnoreCase))
        {
            return "人民币";
        }

        return text;
    }

    private static string FormatShortBankDate(string value)
    {
        var text = CleanPdfValue(value);
        return DateTime.TryParseExact(text, "yyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : text;
    }

    private static bool IsCorporateSerialToken(string value)
    {
        var text = CleanPdfValue(value);
        return text.Length >= 4
            && Regex.IsMatch(text, @"^[0-9A-Za-z._:-]+$")
            && !Regex.IsMatch(text, @"^[+-]?\d[\d,]*\.\d{2}$");
    }

    private static bool IsPdfMoneyToken(string value)
    {
        return Regex.IsMatch(CleanPdfValue(value), @"^[+-]?\d[\d,]*\.\d{2}$");
    }

    private static BocCorporateDetailParts SplitBocCorporateDetail(string value)
    {
        var detail = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(detail))
        {
            return default;
        }

        var segments = detail.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(CleanPdfValue)
            .Where(segment => !string.IsNullOrWhiteSpace(segment))
            .ToArray();
        var voucherNumber = GetBocCorporateVoucherNumber(segments);
        var businessNumber = string.Empty;
        var textParts = new List<string>();
        foreach (var part in segments)
        {
            if (string.Equals(part, voucherNumber, StringComparison.Ordinal))
            {
                continue;
            }

            var textTokens = new List<string>();
            foreach (var token in Regex.Split(part, @"\s+", RegexOptions.CultureInvariant))
            {
                var valueToken = CleanPdfValue(token);
                if (string.IsNullOrWhiteSpace(valueToken))
                {
                    continue;
                }

                if (string.Equals(valueToken, voucherNumber, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(businessNumber) && IsBocCorporateBusinessNumber(valueToken))
                {
                    businessNumber = valueToken;
                    continue;
                }

                textTokens.Add(valueToken);
            }

            var textPart = CleanPdfValue(string.Join(" ", textTokens));
            if (!string.IsNullOrWhiteSpace(textPart))
            {
                textParts.Add(textPart);
            }
        }

        var usage = textParts.FirstOrDefault() ?? string.Empty;
        var summary = textParts.Count > 1 ? textParts[^1] : usage;
        return new BocCorporateDetailParts(voucherNumber, usage, businessNumber, usage, summary);
    }

    private static string NormalizeBocCorporateTemplateDetail(string value)
    {
        var detail = CleanPdfValue(value);
        return Regex.Replace(
            detail,
            @"^(?<voucher>(?:BEPS|HVPS)\d{12})(?<business>\d{13,})(?=/)",
            "${voucher} ${business}",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private readonly record struct BocCorporateDetailParts(
        string VoucherNumber,
        string VoucherBusiness,
        string BusinessNumber,
        string Usage,
        string Summary);

    private static bool IsBocCorporateVoucherNumber(string value)
    {
        var token = CleanPdfValue(value);
        return Regex.IsMatch(token, @"^(?:(?:BEPS|HVPS)[A-Z0-9]+|\d{6,})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string GetBocCorporateVoucherNumber(IReadOnlyList<string> segments)
    {
        if (segments.Count == 0)
        {
            return string.Empty;
        }

        return Regex.Split(segments[0], @"\s+", RegexOptions.CultureInvariant)
            .Select(CleanPdfValue)
            .FirstOrDefault(IsBocCorporateVoucherNumber)
            ?? string.Empty;
    }

    private static bool IsBocCorporateBusinessNumber(string value)
    {
        var token = CleanPdfValue(value);
        return Regex.IsMatch(token, @"^\d{13,}$", RegexOptions.CultureInvariant)
            || Regex.IsMatch(token, @"^(?:OBSS|GIRO)[A-Z0-9]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static (string OppositeName, string OppositeBank) SplitBocCorporateCounterparty(string value)
    {
        var text = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty);
        }

        var separatorIndex = text.IndexOf('/');
        if (separatorIndex > 0 && separatorIndex < text.Length - 1)
        {
            return (
                CleanPdfValue(text[..separatorIndex]),
                CleanPdfValue(text[(separatorIndex + 1)..]));
        }

        return (text, string.Empty);
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupLinesByStart(
        IReadOnlyList<PdfTextLine> lines,
        Func<string, bool> isStart,
        Func<string, bool> isIgnored)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        foreach (var line in lines)
        {
            var text = line.Text.Trim();
            if (isIgnored(text))
            {
                continue;
            }

            if (isStart(text))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [line];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupCibRecords(IReadOnlyList<PdfTextLine> lines)
    {
        // Industrial Bank repeats its table header and account metadata on every page. A record
        // must never consume lines from the next page, even when the page ends with its last row.
        var result = new List<IReadOnlyList<PdfTextLine>>();
        foreach (var pageLines in lines.GroupBy(line => line.PageNumber))
        {
            var normalizedLines = pageLines
                .Select(line => new PdfTextLine(
                    line.PageNumber,
                    line.LineNumber,
                    CleanPdfValue(line.Text)))
                .ToList();
            result.AddRange(GroupLinesByStart(normalizedLines, IsCibRecordStart, IsCibIgnoredLine));
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupCibDetailsRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        foreach (var pageLines in lines.GroupBy(line => line.PageNumber))
        {
            var normalizedLines = pageLines
                .Select(line => new PdfTextLine(
                    line.PageNumber,
                    line.LineNumber,
                    CleanPdfValue(line.Text)))
                .ToList();
            result.AddRange(GroupLinesByStart(normalizedLines, IsCibDetailsRecordStart, IsCibIgnoredLine));
        }

        return result;
    }

    private static IReadOnlyList<PdfTextLine> SplitAbcEmbeddedRecordLines(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<PdfTextLine>(lines.Count);
        foreach (var line in lines)
        {
            var parts = SplitAbcEmbeddedRecordText(line.Text);
            if (parts.Count == 0)
            {
                continue;
            }

            if (parts.Count == 1)
            {
                result.Add(line);
                continue;
            }

            foreach (var part in parts)
            {
                result.Add(new PdfTextLine(line.PageNumber, line.LineNumber, part));
            }
        }

        return result;
    }

    private static IReadOnlyList<string> SplitAbcEmbeddedRecordText(string text)
    {
        var cleaned = CleanPdfValue(text);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return [];
        }

        var matches = Regex.Matches(cleaned, @"(?<!^)(?=\d{8}\s+(?:\d{6}\s+)?\S+\s+[+-]?\d[\d,]*\.\d{2}\s+[+-]?\d[\d,]*\.\d{2})");
        if (matches.Count == 0)
        {
            return [cleaned];
        }

        var indexes = matches.Select(match => match.Index).Prepend(0).Append(cleaned.Length).Distinct().OrderBy(item => item).ToList();
        var parts = new List<string>();
        for (var index = 0; index < indexes.Count - 1; index++)
        {
            var part = CleanPdfValue(cleaned[indexes[index]..indexes[index + 1]]);
            if (!string.IsNullOrWhiteSpace(part))
            {
                parts.Add(part);
            }
        }

        return parts;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupIcbcRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        foreach (var line in lines)
        {
            var text = line.Text.Trim();
            if (IsIcbcIgnoredLine(text))
            {
                continue;
            }

            if (Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}$"))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [line];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupCcbRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var repeatedPageSignatureLines = lines
            .Where(line => line.LineNumber == 1)
            .Select(line => CleanPdfValue(line.Text))
            .Where(text => Regex.IsMatch(text, @"^[A-Za-z0-9]{8,32}$"))
            .GroupBy(text => text, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        var filtered = lines
            .Where(line => !IsCcbIgnoredLine(line.Text.Trim())
                && !(line.LineNumber == 1
                    && repeatedPageSignatureLines.Contains(CleanPdfValue(line.Text))))
            .ToList();
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        var pendingPrefix = new List<PdfTextLine>();

        for (var index = 0; index < filtered.Count; index++)
        {
            var line = filtered[index];
            var text = line.Text.Trim();
            var nextText = index + 1 < filtered.Count ? filtered[index + 1].Text.Trim() : string.Empty;
            if (IsCcbRecordStart(text) || IsCcbRecordStartWithoutSummary(text) || IsCcbSplitRecordStart(text, nextText))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [];
                if (pendingPrefix.Count > 0)
                {
                    current.AddRange(pendingPrefix);
                    pendingPrefix = [];
                }

                current.Add(line);
                continue;
            }

            if (IsCcbLeadingLineForSummary(text) && IsCcbRecordStartWithoutSummary(nextText))
            {
                pendingPrefix = [line];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupCmbcRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        var voucherParts = new List<string>();
        foreach (var line in lines)
        {
            var text = line.Text.Trim();
            if (IsCmbcIgnoredLine(text))
            {
                continue;
            }

            var voucherMatch = Regex.Match(text, @"^卡\s+(?<part>\d+)$");
            if (voucherMatch.Success)
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                    current = [];
                }

                voucherParts = [voucherMatch.Groups["part"].Value];
                continue;
            }

            if (voucherParts.Count == 1 && Regex.IsMatch(text, @"^\d{4,}$"))
            {
                voucherParts.Add(text);
                continue;
            }

            if (Regex.IsMatch(text, @"^\d{4}/\d{2}/\d{2}\s+\d{2}:\d{2}:\d{2}\s+"))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                var voucherText = voucherParts.Count > 0
                    ? new PdfTextLine(line.PageNumber, line.LineNumber, string.Concat(voucherParts))
                    : new PdfTextLine(line.PageNumber, line.LineNumber, string.Empty);
                current = [voucherText, line];
                voucherParts = [];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupPsbcRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        foreach (var line in lines)
        {
            var text = line.Text.Trim();
            if (IsPsbcIgnoredLine(text))
            {
                continue;
            }

            if (IsPsbcRecordStart(text))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [line];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupWechatRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        for (var index = 0; index < lines.Count; index++)
        {
            if (IsWechatRecordStartAt(lines, index))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [lines[index]];
                continue;
            }

            var text = CleanPdfValue(lines[index].Text);
            if (current.Count > 0 && IsWechatFooterStartLine(text))
            {
                result.Add(current);
                current = [];
                continue;
            }

            if (current.Count > 0 && !IsWechatIgnoredLine(text))
            {
                current.Add(lines[index]);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PdfTextLine>> GroupAlipayRecords(IReadOnlyList<PdfTextLine> lines)
    {
        var result = new List<IReadOnlyList<PdfTextLine>>();
        var current = new List<PdfTextLine>();
        foreach (var line in lines)
        {
            var text = line.Text;
            if (IsAlipayIgnoredLine(text))
            {
                continue;
            }

            if (IsAlipayRecordStart(text))
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                }

                current = [line];
                continue;
            }

            if (current.Count > 0)
            {
                current.Add(line);
            }
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    private static bool IsBocRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}\s+");
    }

    private static bool IsCcbRecordStart(string text)
    {
        return Regex.IsMatch(
            NormalizeCcbMoneySpacing(text),
            @"^\d+\s+.+?\s+\d{8}\s+[+-]?\d[\d,]*\.\d{2}\s+[+-]?\d[\d,]*\.\d{2}(?:\s+.*)?$");
    }

    private static bool IsAbcRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d{8}\s+(?:\d{6}\s+)?\S+\s+[+-]?\d[\d,]*\.\d{2}\s+[+-]?\d[\d,]*\.\d{2}");
    }

    private static bool IsAbcPersonalHeaderWord(PdfTextWord word)
    {
        return word.Text is "交易日期" or "交易时间" or "交易摘要" or "交易金额" or "本次余额"
            or "对手信息" or "日志号" or "交易渠道" or "交易附言";
    }

    private static bool IsAbcPersonalFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return value.StartsWith("该交易明细因不可预测的非人控技术原因可能导致数据缺失", StringComparison.Ordinal)
            || Regex.IsMatch(value, @"^第\d+页[，,]\s*共\d+页$");
    }

    private static bool IsPingAnRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d+\s+\d{4}-\d{2}-\d{2}\s+[+-]?\d[\d,]*(?:\.\d+)?\s+[+-]?\d[\d,]*(?:\.\d+)?\s+");
    }

    private static bool IsSpdbRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d{8}\s+\d{6}\s+\d{8,}$");
    }

    private static bool IsCibRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}\s+\d{2}");
    }

    private static bool IsCibDetailsRecordStart(string text)
    {
        return Regex.IsMatch(CleanPdfValue(text), @"^\d{4}-\d{2}-\d{2}$");
    }

    private static bool IsPsbcRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}$");
    }

    private static bool IsCgbRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:?$")
            || Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}\s+");
    }

    private static bool IsHuaxiaRecordStart(string text)
    {
        return Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}\s+");
    }

    private static bool IsWechatRecordStartAt(IReadOnlyList<PdfTextLine> lines, int index)
    {
        if (index + 3 >= lines.Count)
        {
            return false;
        }

        var first = CleanPdfValue(lines[index].Text);
        var second = CleanPdfValue(lines[index + 1].Text);
        var date = CleanPdfValue(lines[index + 2].Text);
        var time = CleanPdfValue(lines[index + 3].Text);
        return Regex.IsMatch(first, @"^\d{16,}$")
            && Regex.IsMatch(second, @"^\d{6,}$")
            && Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$")
            && Regex.IsMatch(time, @"^\d{2}:\d{2}:\d{2}$");
    }

    private static bool IsAlipayRecordStart(string text)
    {
        return AlipayRecordStartRegex().IsMatch(text)
            || text == "不计";
    }

    [GeneratedRegex(@"^(?:\u6536\u5165|\u652f\u51fa|\u4e0d\u8ba1\u6536\u652f)\s+", RegexOptions.CultureInvariant)]
    private static partial Regex AlipayRecordStartRegex();

    [GeneratedRegex(@"^(?<direction>\u6536\u5165|\u652f\u51fa|\u4e0d\u8ba1\u6536\u652f)\s+(?<rest>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex AlipayDirectionRegex();

    [GeneratedRegex(@"^(?:(?<payment>.+?)\s+)?(?<amount>\d[\d,]*\.\d{2})\s+(?<order>\S+)(?:\s+(?<tail>.*))?$", RegexOptions.CultureInvariant)]
    private static partial Regex AlipayAmountAndOrderRegex();

    [GeneratedRegex(@"^(?:.+?\s+)?\d[\d,]*\.\d{2}\s+\S+", RegexOptions.CultureInvariant)]
    private static partial Regex AlipayAmountLineRegex();

    [GeneratedRegex(@"^\d[\d,]*\.\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex AlipayAmountRegex();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex AlipayDateRegex();

    [GeneratedRegex(@"^\d{2}:\d{2}:\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex AlipayTimeRegex();

    private static bool IsCcbRecordStartWithoutSummary(string text)
    {
        return Regex.IsMatch(
            NormalizeCcbMoneySpacing(text),
            @"^\d+\s+\d{8}\s+[+-]?\d[\d,]*\.\d{2}\s+[+-]?\d[\d,]*\.\d{2}(?:\s+.*)?$");
    }

    private static bool IsCcbSplitRecordStart(string text, string nextText)
    {
        var normalizedText = NormalizeCcbMoneySpacing(text);
        var normalizedNextText = NormalizeCcbMoneySpacing(nextText);
        return Regex.IsMatch(normalizedText, @"^\d+\s+\S+")
            && !Regex.IsMatch(normalizedText, @"\d{8}\s+[+-]?\d[\d,]*\.\d{2}")
            && Regex.IsMatch(normalizedNextText, @"^\S+\s+\d{8}\s+[+-]?\d[\d,]*\.\d{2}\s+[+-]?\d[\d,]*\.\d{2}(?:\s+.*)?$");
    }

    private static string NormalizeCcbMoneySpacing(string value)
    {
        // This is intentionally CCB-specific. It repairs a PDF text-extraction
        // artifact without relaxing numeric parsing for other bank formats.
        return Regex.Replace(value ?? string.Empty, @"(?<=\d)\.\s+(?=\d{2}(?:\s|$))", ".");
    }

    private static bool IsCcbAnyRecordStart(IReadOnlyList<PdfTextLine> group, int index)
    {
        var text = group[index].Text.Trim();
        var nextText = index + 1 < group.Count ? group[index + 1].Text.Trim() : string.Empty;
        return IsCcbRecordStart(text)
            || IsCcbRecordStartWithoutSummary(text)
            || IsCcbSplitRecordStart(text, nextText);
    }

    private static bool IsCcbLeadingLineForSummary(string text)
    {
        return text.Contains('/', StringComparison.Ordinal)
            && Regex.IsMatch(text, @"\d{6,}.*\/|\/.*\d{6,}");
    }

    private static bool IsBocIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("中国银行交易流水明细清单", StringComparison.Ordinal)
            || text.Contains("交易区间：", StringComparison.Ordinal)
            || text.Contains("借记卡号：", StringComparison.Ordinal)
            || text.Contains("按收支筛选：", StringComparison.Ordinal)
            || text.Contains("记账日期", StringComparison.Ordinal)
            || text.Contains("温馨提示", StringComparison.Ordinal);
    }

    private static bool IsIcbcIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || IsIcbcPageFooterLine(text)
            || text.Contains("中国工商银行借记账户历史明细", StringComparison.Ordinal)
            || text.Contains("请扫描二维码", StringComparison.Ordinal)
            || text.Contains("识别明细真伪", StringComparison.Ordinal)
            || text.Contains("卡号", StringComparison.Ordinal)
            || text.Contains("交易日期", StringComparison.Ordinal)
            || text.Contains("本页支出算术合计", StringComparison.Ordinal)
            || text.Contains("本页收入算术合计", StringComparison.Ordinal)
            || text.Contains("本页交易笔数", StringComparison.Ordinal)
            || text.Contains("下单时间", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^中国工商银行\s+\d+\s+\d{4}-\d{2}-\d{2}")
            || (text.Contains("共", StringComparison.Ordinal) && text.Contains("页", StringComparison.Ordinal));
    }

    private static bool IsIcbcPageFooterLine(string text)
    {
        var compact = Regex.Replace(CleanPdfValue(text), @"\s+", string.Empty);
        return Regex.IsMatch(
            compact,
            @"^[\p{IsCJKUnifiedIdeographs}A-Za-z0-9()\uFF08\uFF09\-]{2,40}\u652F\u884C$");
    }

    private static bool IsCcbIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("中国建设银行个人活期账户全部交易明细", StringComparison.Ordinal)
            || text.Contains("卡号/账号:", StringComparison.Ordinal)
            || text.Contains("当前时间段收支金额合计", StringComparison.Ordinal)
            || text.Contains("序号 摘要", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"生成时间\s*[：:]")
            || text.Contains("温馨提示", StringComparison.Ordinal);
    }

    private static bool IsCmbcIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("个人账户对账单", StringComparison.Ordinal)
            || text.Contains("客户姓名:", StringComparison.Ordinal)
            || text.Contains("开户机构:", StringComparison.Ordinal)
            || text.Contains("凭证类型", StringComparison.Ordinal)
            || text.Contains("打印渠道:", StringComparison.Ordinal)
            || text.Contains("交易总额", StringComparison.Ordinal);
    }

    private static bool IsAbcIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("中国农业银行账户活期交易明细清单", StringComparison.Ordinal)
            || text.Contains("户名：", StringComparison.Ordinal)
            || text.Contains("户名:", StringComparison.Ordinal)
            || text.Contains("币种：", StringComparison.Ordinal)
            || text.Contains("币种:", StringComparison.Ordinal)
            || text.Contains("起止日期：", StringComparison.Ordinal)
            || text.Contains("起止日期:", StringComparison.Ordinal)
            || text.Contains("电子流水号：", StringComparison.Ordinal)
            || text.Contains("电子流水号:", StringComparison.Ordinal)
            || text.Contains("交易日期 交易时间", StringComparison.Ordinal)
            || text.Contains("明细内容仅供参考", StringComparison.Ordinal);
    }

    private static bool IsPingAnIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text == "PAB"
            || text == "*"
            || text.Contains("清单编号", StringComparison.Ordinal)
            || text.Contains("List Number", StringComparison.Ordinal)
            || text.Contains("平安银行个人账户交易明细清单", StringComparison.Ordinal)
            || text.Contains("Transaction Details List of Personal Account", StringComparison.Ordinal)
            || text.Contains("序号No.", StringComparison.Ordinal)
            || text.Contains("余额Balance", StringComparison.Ordinal)
            || text.Contains("交易对手信息", StringComparison.Ordinal)
            || text.Contains("Counterparty", StringComparison.Ordinal)
            || text.Contains("Information", StringComparison.Ordinal)
            || text.Contains("当前第", StringComparison.Ordinal)
            || text.Contains("Page ", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"共\s*\d+\s*页\s*[，,]?\s*\d+\s*/\s*\d+\s*$")
            || text.Contains("银行签章", StringComparison.Ordinal)
            || text.Contains("Account Name:", StringComparison.Ordinal)
            || text.Contains("A/C No:", StringComparison.Ordinal)
            || text.Contains("Deposit Type:", StringComparison.Ordinal)
            || text.Contains("Currency:", StringComparison.Ordinal)
            || text.Contains("Sub branch:", StringComparison.Ordinal)
            || text.Contains("Operator Sub branch:", StringComparison.Ordinal)
            || text.Contains("Transaction Starting-Ending Date:", StringComparison.Ordinal)
            || text.Contains("Details Scope:", StringComparison.Ordinal)
            || text.Contains("户名：", StringComparison.Ordinal)
            || text.Contains("卡号/账号：", StringComparison.Ordinal)
            || text.Contains("存款类型：", StringComparison.Ordinal)
            || text.Contains("币种：", StringComparison.Ordinal)
            || text.Contains("开户行：", StringComparison.Ordinal)
            || text.Contains("受理行：", StringComparison.Ordinal)
            || text.Contains("交易起止日期：", StringComparison.Ordinal)
            || text.Contains("明细范围：", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^JYLS\S+\s+\d{4}-\d{2}-\d{2}")
            || Regex.IsMatch(text, @"^\S+\s+\d{10,}\s+活期$")
            || Regex.IsMatch(text, @"^(RMB|人民币)\s+.*银行")
            || Regex.IsMatch(text, @"^\d{8}\s*-\s*\d{8}\s+全部交易$")
            || text == "平安银行总行";
    }

    private static bool IsPingAnPositionedHeaderWord(PdfTextWord word)
    {
        return word.Text is "序号" or "交易日期" or "交易金额" or "余额" or "交易地点" or "摘要" or "备注" or "交易对手信息"
            or "No." or "Transaction" or "Date" or "Amount" or "Balance" or "Trading" or "Place" or "Remark" or "Notes" or "Counterparty" or "Information";
    }

    private static bool IsPingAnPositionedFooterWord(string text)
    {
        var value = CleanPdfValue(text);
        return value.StartsWith("平安银行（银行签章）", StringComparison.Ordinal)
            || value.StartsWith("当前第", StringComparison.Ordinal)
            || value.StartsWith("Page", StringComparison.Ordinal)
            || Regex.IsMatch(value, @"共\s*\d+\s*页\s*[，,]?\s*\d+\s*/\s*\d+\s*$");
    }

    private static bool IsPingAnWatermarkWord(PdfTextWord word)
    {
        return word.Text is "P" or "A" or "B";
    }

    private static bool IsSpdbIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("上海浦东发展银行个人客户交易流水专用回单", StringComparison.Ordinal)
            || text.Contains("Transaction Statement of Shanghai Pudong Development Bank", StringComparison.Ordinal)
            || text.Contains("户名:", StringComparison.Ordinal)
            || text.Contains("Name:", StringComparison.Ordinal)
            || text.Contains("币种:", StringComparison.Ordinal)
            || text.Contains("Currency:", StringComparison.Ordinal)
            || text.Contains("交易日期", StringComparison.Ordinal)
            || text.Contains("Date", StringComparison.Ordinal)
            || text.Contains("交易时间", StringComparison.Ordinal)
            || text.Contains("Time", StringComparison.Ordinal)
            || text.Contains("交易账号", StringComparison.Ordinal)
            || text.Contains("Transaction", StringComparison.Ordinal)
            || text.Contains("Account", StringComparison.Ordinal)
            || text.Contains("交易名称", StringComparison.Ordinal)
            || text.Contains("Name", StringComparison.Ordinal)
            || text.Contains("交易金额", StringComparison.Ordinal)
            || text.Contains("Amount", StringComparison.Ordinal)
            || text.Contains("账户余额", StringComparison.Ordinal)
            || text.Contains("Balance", StringComparison.Ordinal)
            || text.Contains("对手姓名", StringComparison.Ordinal)
            || text.Contains("Counter", StringComparison.Ordinal)
            || text.Contains("Party", StringComparison.Ordinal)
            || text.Contains("对手账号", StringComparison.Ordinal)
            || text.Contains("Opponent", StringComparison.Ordinal)
            || text.Contains("交易摘要", StringComparison.Ordinal)
            || text.Contains("Summary", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^第\d+页/共\d+页")
            || Regex.IsMatch(text, @"^Page\s+\d+\s+of\s+\d+$", RegexOptions.IgnoreCase);
    }

    private static bool IsCibIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || IsCibPageFooterLine(text)
            || text is "Transaction" or "Amount" or "Account Name" or "Account No." or "Use/Remark"
            || text.Contains("Transaction Time", StringComparison.Ordinal)
            || text.Contains("Accounting Date", StringComparison.Ordinal)
            || text.Contains("Transaction Type", StringComparison.Ordinal)
            || text.Contains("Expenditure", StringComparison.Ordinal)
            || text.Contains("Income", StringComparison.Ordinal)
            || text.Contains("Transaction Amount", StringComparison.Ordinal)
            || text.Contains("Account Balance", StringComparison.Ordinal)
            || text.Contains("Transaction Usage", StringComparison.Ordinal)
            || text.Contains("Counterparty", StringComparison.Ordinal)
            || text.Contains("交易时间", StringComparison.Ordinal)
            || text.Contains("记账日期", StringComparison.Ordinal)
            || text.Contains("交易金额", StringComparison.Ordinal)
            || text.Contains("账户余额", StringComparison.Ordinal)
            || text.Contains("交易用途", StringComparison.Ordinal)
            || text.Contains("对方账户/对方银行", StringComparison.Ordinal)
            || text.Contains("兴业银行交易流水", StringComparison.Ordinal)
            || text.Contains("Industrial Bank Transaction Details", StringComparison.Ordinal)
            || text.Contains("Account Name:", StringComparison.Ordinal)
            || text.Contains("Account No.:", StringComparison.Ordinal)
            || text.Contains("Currency:", StringComparison.Ordinal)
            || text.Contains("Account Type:", StringComparison.Ordinal)
            || text.Contains("Income and Expenditure Categories:", StringComparison.Ordinal)
            || text.Contains("Transfer Amount Range:", StringComparison.Ordinal)
            || text.Contains("Use/Remark:", StringComparison.Ordinal)
            || text.Contains("Print Time:", StringComparison.Ordinal)
            || text.Contains("户 名：", StringComparison.Ordinal)
            || text.Contains("账号：", StringComparison.Ordinal)
            || text.Contains("币 种：", StringComparison.Ordinal)
            || text.Contains("账户类型：", StringComparison.Ordinal)
            || text.Contains("收支类别：", StringComparison.Ordinal)
            || text.Contains("转账金额区间：", StringComparison.Ordinal)
            || text.Contains("对方户名：", StringComparison.Ordinal)
            || text.Contains("对方账号：", StringComparison.Ordinal)
            || text.Contains("交易类型：", StringComparison.Ordinal)
            || text.Contains("用途/备注：", StringComparison.Ordinal)
            || text.Contains("打印日期：", StringComparison.Ordinal)
            || text.Contains("说明：", StringComparison.Ordinal)
            || text.Contains("交易明细涉及您的个人隐私", StringComparison.Ordinal)
            || text.Contains("交易明细内容仅供个人参考", StringComparison.Ordinal)
            || text.Contains("sealPos", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^(支出|收入)\s+¥")
            || Regex.IsMatch(text, @"^兴业银行\s+\d{4}-\d{2}-\d{2}")
            || Regex.IsMatch(text, @"^行\s+\d{4}-\d{2}-\d{2}")
            || Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}-\d{4}-\d{2}-\d{2}$");
    }

    private static bool IsCibPageFooterLine(string text)
    {
        var value = CleanPdfValue(text);
        return value.StartsWith("\u4ea4\u6613\u7c7b\u578b\uff1a", StringComparison.Ordinal)
            || value.StartsWith("\u8f6c\u8d26\u91d1\u989d\u533a\u95f4\uff1a", StringComparison.Ordinal)
            || value.StartsWith("\u5bf9\u65b9\u6237\u540d\uff1a", StringComparison.Ordinal)
            || value.StartsWith("\u5bf9\u65b9\u8d26\u53f7\uff1a", StringComparison.Ordinal)
            || value.StartsWith("\u7528\u9014/\u5907\u6ce8\uff1a", StringComparison.Ordinal)
            || value.StartsWith("\u6253\u5370\u65e5\u671f\uff1a", StringComparison.Ordinal)
            || value.StartsWith("Transaction Type:", StringComparison.Ordinal)
            || value.StartsWith("Transfer Amount Range:", StringComparison.Ordinal)
            || value.StartsWith("Counterparty's Account Name:", StringComparison.Ordinal)
            || value.StartsWith("Counterparty's Account No.:", StringComparison.Ordinal)
            || value.StartsWith("Use/Remark:", StringComparison.Ordinal)
            || value.StartsWith("Print Time:", StringComparison.Ordinal)
            || Regex.IsMatch(value, @"^(?:\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}\s*)+$")
            || Regex.IsMatch(value, @"^\d{4}\u5e74\d{2}\u6708\d{2}\u65e5(?:\s+[\d.:]+)?$");
    }

    private static bool IsPsbcIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("中国邮政储蓄银行借记账户历史明细", StringComparison.Ordinal)
            || text.Contains("卡号/账号：", StringComparison.Ordinal)
            || text.Contains("交易时间 子账号", StringComparison.Ordinal)
            || text.Contains("温馨提示", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^第\s*\d+\s*页\s*/\s*共\s*\d+\s*页$");
    }

    private static bool IsCgbIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("广发银行股份有限公司", StringComparison.Ordinal)
            || text.Contains("个人账户交易流水证明", StringComparison.Ordinal)
            || text.Contains("交易时间 币种", StringComparison.Ordinal)
            || text.Contains("账号:", StringComparison.Ordinal)
            || text.Contains("户名:", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^日期：\d{4}-\d{2}-\d{2}")
            || Regex.IsMatch(text, @"^第\s*\d+\s*页");
    }

    private static bool IsHuaxiaIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("Accounting Date", StringComparison.Ordinal)
            || text.Contains("Description", StringComparison.Ordinal)
            || text.Contains("Transaction Amount", StringComparison.Ordinal)
            || text.Contains("Transaction Unit", StringComparison.Ordinal)
            || text.Contains("Counterparty", StringComparison.Ordinal)
            || text.Contains("Remarks", StringComparison.Ordinal)
            || text is "记账日期" or "摘要" or "交易金额" or "余额" or "交易机构" or "对方姓名" or "对方卡/账号" or "对方开户行" or "附言"
            || text.Contains("根据信息保护", StringComparison.Ordinal)
            || text.Contains("流水中手机号", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^总\d+页\s+第\d+页$")
            || Regex.IsMatch(text, @"^第\d+页\s*/\s*共\d+页$");
    }

    private static bool IsWechatIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || IsWechatFooterLine(text)
            || text.Contains("微信支付交易明细证明", StringComparison.Ordinal)
            || text.Contains("交易单号", StringComparison.Ordinal)
            || text.Contains("具体交易明细", StringComparison.Ordinal)
            || text.Contains("交易明细对应时间段", StringComparison.Ordinal)
            || text.Contains("兹证明", StringComparison.Ordinal)
            || text.Contains("币种", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^编号\s*:?");
    }

    private static bool IsWechatFooterStartLine(string text)
    {
        var value = CleanPdfValue(text);
        return value.StartsWith("\u8BF4\u660E", StringComparison.Ordinal)
            || value.StartsWith("\u8BF4\u660E\uFF1A", StringComparison.Ordinal);
    }

    private static bool IsWechatFooterLine(string text)
    {
        var value = CleanPdfValue(text);
        if (IsWechatFooterStartLine(value))
        {
            return true;
        }

        if (Regex.IsMatch(value, @"^\d+\.\s*")
            && (value.Contains("\u5FAE\u4FE1\u652F\u4ED8\u4EA4\u6613\u660E\u7EC6\u8BC1\u660E", StringComparison.Ordinal)
                || value.Contains("\u96F6\u94B1", StringComparison.Ordinal)
                || value.Contains("\u96F6\u94B1\u901A", StringComparison.Ordinal)
                || value.Contains("\u7EA2\u5305", StringComparison.Ordinal)
                || value.Contains("\u8F6C\u8D26", StringComparison.Ordinal)
                || value.Contains("\u4E8C\u7EF4\u7801", StringComparison.Ordinal)
                || value.Contains("\u4EA4\u6613\u5BF9\u65B9", StringComparison.Ordinal)
                || value.Contains("\u6536\u5165", StringComparison.Ordinal)
                || value.Contains("\u652F\u51FA", StringComparison.Ordinal)
                || value.Contains("\u8D22\u4ED8\u901A", StringComparison.Ordinal)))
        {
            return true;
        }

        return value is "\u8D22\u4ED8\u901A\u652F\u4ED8\u79D1\u6280\u6709\u9650\u516C\u53F8" or "\u76D6\u7AE0"
            || value.Contains("\u8D22\u4ED8\u901A\u652F\u4ED8\u79D1\u6280\u6709\u9650\u516C\u53F8\u76D6\u7AE0", StringComparison.Ordinal);
    }

    private static bool IsAlipayIgnoredLine(string text)
    {
        return IsCommonIgnoredLine(text)
            || text.Contains("支付宝支付科技有限公司", StringComparison.Ordinal)
            || text.Contains("交易流水证明", StringComparison.Ordinal)
            || text.Contains("兹证明", StringComparison.Ordinal)
            || text.Contains("币种：", StringComparison.Ordinal)
            || text.Contains("交易时间段：", StringComparison.Ordinal)
            || text.Contains("交易类型：", StringComparison.Ordinal)
            || text.Contains("收/支 交易对方", StringComparison.Ordinal)
            || Regex.IsMatch(text, @"^编号:");
    }

    private static bool IsCommonIgnoredLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        return text.Contains("END", StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(text, @"^[-—_=\s]+$")
            || Regex.IsMatch(text, @"^第\s*\d+\s*页")
            || Regex.IsMatch(text, @"^-?\s*第\d+页/共\d+页\s*-?$")
            || Regex.IsMatch(text, @"^页数[:：]");
    }

    private static string JoinGroupText(IEnumerable<PdfTextLine> group)
    {
        return Regex.Replace(string.Join(' ', group.Select(item => item.Text.Trim())), @"\s+", " ").Trim();
    }

    private static IReadOnlyList<string> SplitWords(string text)
    {
        return Regex.Split(text.Trim(), @"\s+")
            .Select(CleanPdfValue)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
    }

    private static string CleanPdfValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = value;
        if (text.IndexOf('\u0001') >= 0)
        {
            text = text.Replace('\u0001', ' ');
        }

        if (text.IndexOf('\0') >= 0)
        {
            text = text.Replace('\0', '.');
        }

        if (HasPdfWhitespace(text))
        {
            text = Regex.Replace(text.Replace('\u00a0', ' ').Trim(), @"\s+", " ");
        }

        if (text.Length == 0 || (text[0] != '-' && text[0] != '—' && text[0] != '_'))
        {
            return text;
        }
        return Regex.IsMatch(text, @"^[-—_\s]+$") ? string.Empty : text;
    }

    private static bool HasPdfWhitespace(string value)
    {
        if (value.AsSpan().IndexOfAny(PdfWhitespaceCharacters) >= 0)
        {
            return true;
        }

        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizePdfPrintTime(string value)
    {
        var compact = Regex.Replace(CleanPdfValue(value), @"\s+", string.Empty);
        return DateTime.TryParseExact(
            compact,
            ["yyyy-MM-ddHH:mm:ss", "yyyy/MM/ddHH:mm:ss", "yyyyMMddHH:mm:ss"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : CleanPdfValue(value);
    }

    private static DateTime? ParseDateTimeOrNull(string value)
    {
        return PdfImportTabularMapper.TryParseDateTime(value, out var dateTime) ? dateTime : null;
    }

    private static double? ParseDoubleOrNull(string value)
    {
        return PdfImportTabularMapper.TryParseDouble(value, out var number) ? number : null;
    }

    private static int FindLastCounterpartyAccountIndex(IReadOnlyList<string> tokens)
    {
        for (var index = tokens.Count - 1; index >= 0; index--)
        {
            var token = tokens[index];
            var plain = token.Replace("*", string.Empty, StringComparison.Ordinal)
                .Replace("/", string.Empty, StringComparison.Ordinal)
                .Replace("-", string.Empty, StringComparison.Ordinal);

            if (plain.Length >= 8 && Regex.IsMatch(token, @"^[0-9A-Za-z*\/-]+$"))
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindLastCibCounterpartyAccountIndex(IReadOnlyList<string> tokens)
    {
        for (var index = tokens.Count - 1; index >= 0; index--)
        {
            if (Regex.IsMatch(CleanPdfValue(tokens[index]), @"^\d{6,}$"))
            {
                return index;
            }
        }

        return -1;
    }

    private static void SplitBocBeforeCounterparty(
        IReadOnlyList<string> tokens,
        out string tradePlace,
        out string remark,
        out string oppositeName)
    {
        tradePlace = string.Empty;
        remark = string.Empty;
        oppositeName = string.Empty;

        if (tokens.Count == 0)
        {
            return;
        }

        var dashIndexes = tokens
            .Select((value, index) => new { value, index })
            .Where(item => string.IsNullOrWhiteSpace(CleanPdfValue(item.value)))
            .Select(item => item.index)
            .ToList();

        if (dashIndexes.Count >= 2)
        {
            tradePlace = CleanPdfValue(string.Join(' ', tokens.Take(dashIndexes[0])));
            remark = CleanPdfValue(string.Join(' ', tokens.Skip(dashIndexes[0] + 1).Take(dashIndexes[1] - dashIndexes[0] - 1)));
            oppositeName = CleanPdfValue(string.Join(' ', tokens.Skip(dashIndexes[1] + 1)));
            return;
        }

        if (dashIndexes.Count == 1)
        {
            var dashIndex = dashIndexes[0];
            tradePlace = CleanPdfValue(string.Join(' ', tokens.Take(dashIndex)));
            var afterDash = tokens.Skip(dashIndex + 1)
                .Select(CleanPdfValue)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .ToList();

            if (afterDash.Count >= 2)
            {
                remark = afterDash[0];
                oppositeName = CleanPdfValue(string.Join(' ', afterDash.Skip(1)));
                return;
            }

            if (afterDash.Count == 1)
            {
                oppositeName = afterDash[0];
                return;
            }
        }

        var cleanedTokens = tokens
            .Select(CleanPdfValue)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
        if (cleanedTokens.Count == 0)
        {
            return;
        }

        if (IsBocTradePlaceToken(cleanedTokens[0]))
        {
            var placeEnd = 0;
            while (placeEnd + 1 < cleanedTokens.Count && IsBocTradePlaceContinuation(cleanedTokens[placeEnd + 1]))
            {
                placeEnd++;
            }

            tradePlace = CleanPdfValue(string.Join(' ', cleanedTokens.Take(placeEnd + 1)));
            SplitBocRemarkAndOpposite(cleanedTokens.Skip(placeEnd + 1).ToList(), requireRemarkCue: true, out remark, out oppositeName);
            return;
        }

        SplitBocRemarkAndOpposite(cleanedTokens, requireRemarkCue: false, out remark, out oppositeName);
    }

    private static void SplitBocRemarkAndOpposite(
        IReadOnlyList<string> tokens,
        bool requireRemarkCue,
        out string remark,
        out string oppositeName)
    {
        remark = string.Empty;
        oppositeName = string.Empty;
        if (tokens.Count == 0)
        {
            return;
        }

        if (tokens.Count == 1)
        {
            oppositeName = tokens[0];
            return;
        }

        if (!requireRemarkCue || IsBocLikelyRemark(tokens[0]))
        {
            remark = tokens[0];
            oppositeName = CleanPdfValue(string.Join(' ', tokens.Skip(1)));
            return;
        }

        oppositeName = CleanPdfValue(string.Join(' ', tokens));
    }

    private static bool IsBocTradePlaceToken(string value)
    {
        return value.Contains("银行", StringComparison.Ordinal)
            || value.Contains("支行", StringComparison.Ordinal)
            || value.Contains("分行", StringComparison.Ordinal)
            || value.Contains("营业部", StringComparison.Ordinal);
    }

    private static bool IsBocTradePlaceContinuation(string value)
    {
        return value.Contains("营业部", StringComparison.Ordinal)
            || value.Contains("支行", StringComparison.Ordinal)
            || value.Contains("分行", StringComparison.Ordinal);
    }

    private static bool IsBocLikelyRemark(string value)
    {
        return value.Contains("转账", StringComparison.Ordinal)
            || value.Contains("付款", StringComparison.Ordinal)
            || value.Contains("财付通", StringComparison.Ordinal)
            || value.Contains("微信", StringComparison.Ordinal)
            || value.Contains("支付宝", StringComparison.Ordinal);
    }

    private static (string Place, string OppositeAccount, string OppositeName) SplitCcbPlaceAndCounterparty(string rest)
    {
        var text = CleanPdfValue(rest);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty, string.Empty);
        }

        // The first slash separates the CCB account and account-name columns.
        // A wrapped account name may itself contain another slash, for example
        // "617290073990003/抖音支付-抖音电商/格物致品".
        var slashIndex = text.IndexOf('/');
        if (slashIndex <= 0 || slashIndex >= text.Length - 1)
        {
            // Some CCB reversal rows contain only a counterparty name (no account
            // and therefore no slash). Flattened PDF text joins that final-column
            // name to the masked location cell, for example "*** 吴虹毅".
            var maskedPlaceWithName = Regex.Match(text, @"^(?<place>\*{3})\s+(?<name>\S.*)$");
            if (maskedPlaceWithName.Success)
            {
                return (
                    CleanPdfValue(maskedPlaceWithName.Groups["place"].Value),
                    string.Empty,
                    CleanPdfValue(maskedPlaceWithName.Groups["name"].Value));
            }

            return (text, string.Empty, string.Empty);
        }

        var beforeSlash = text[..slashIndex].Trim();
        var oppositeName = Regex.Replace(
            text[(slashIndex + 1)..].Trim(),
            @"\s*/\s*",
            "/");
        var accountMatch = Regex.Match(beforeSlash, @"(?<account>[0-9A-Za-z*]{4,})$");
        if (!accountMatch.Success)
        {
            // Some masked CCB counterpart accounts include a Chinese platform
            // label, such as "4******抖音电商". The preceding *** still belongs
            // to the separate transaction-place column.
            var maskedPlaceWithAccount = Regex.Match(
                beforeSlash,
                @"^(?<place>\*{3})\s+(?<account>\S.*)$");
            if (maskedPlaceWithAccount.Success)
            {
                return (
                    CleanPdfValue(maskedPlaceWithAccount.Groups["place"].Value),
                    CleanPdfValue(maskedPlaceWithAccount.Groups["account"].Value),
                    CleanPdfValue(oppositeName));
            }

            return (beforeSlash, string.Empty, oppositeName);
        }

        var place = beforeSlash[..accountMatch.Index].Trim();
        return (CleanPdfValue(place), CleanPdfValue(accountMatch.Groups["account"].Value), CleanPdfValue(oppositeName));
    }

    private static string ExtractCcbPrefixSummary(string prefix)
    {
        var text = CleanPdfValue(prefix);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var match = Regex.Match(text, @"^(?<summary>.+?)\s+[0-9A-Za-z*]{6,}\/");
        return match.Success ? CleanPdfValue(match.Groups["summary"].Value) : text;
    }

    private static string ExtractCcbRestSummary(string rest)
    {
        var text = CleanPdfValue(rest);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var accountIndex = Regex.Match(text, @"[0-9A-Za-z*]{6,}\/");
        return accountIndex.Success
            ? CleanPdfValue(text[..accountIndex.Index])
            : text;
    }

    private static string CleanCcbSummary(string value)
    {
        var text = CleanPdfValue(value);
        return Regex.Replace(text, @"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])", string.Empty);
    }

    private static (string Name, string Account, string Bank) SplitNameAccountBank(string rest)
    {
        var text = CleanPdfValue(rest);
        var slashIndex = text.IndexOf('/');
        if (slashIndex > 0 && slashIndex < text.Length - 1)
        {
            var name = text[..slashIndex].Trim();
            var afterSlash = SplitWords(text[(slashIndex + 1)..]).ToList();
            if (afterSlash.Count == 0)
            {
                return (CleanPdfValue(name), string.Empty, string.Empty);
            }

            var slashAccount = afterSlash[0];
            var slashBankStart = 1;
            if (slashAccount.EndsWith("-", StringComparison.Ordinal) && afterSlash.Count > 1 && Regex.IsMatch(afterSlash[1], @"^\d+$"))
            {
                slashAccount = string.Concat(slashAccount, afterSlash[1]);
                slashBankStart = 2;
            }

            return (
                CleanPdfValue(name),
                CleanPdfValue(slashAccount),
                CleanPdfValue(string.Join(' ', afterSlash.Skip(slashBankStart))));
        }

        var tokens = SplitWords(rest).ToList();
        if (tokens.Count == 0)
        {
            return (string.Empty, string.Empty, string.Empty);
        }

        var accountIndex = FindLastCounterpartyAccountIndex(tokens);
        if (accountIndex < 0)
        {
            return (CleanPdfValue(string.Join(' ', tokens)), string.Empty, string.Empty);
        }

        var account = tokens[accountIndex];
        var bankStart = accountIndex + 1;
        if (account.EndsWith("-", StringComparison.Ordinal) && accountIndex + 1 < tokens.Count && Regex.IsMatch(tokens[accountIndex + 1], @"^\d+$"))
        {
            account = string.Concat(account, tokens[accountIndex + 1]);
            bankStart = accountIndex + 2;
        }

        return (
            CleanPdfValue(string.Join(' ', tokens.Take(accountIndex))),
            CleanPdfValue(account),
            CleanPdfValue(string.Join(' ', tokens.Skip(bankStart))));
    }

    private static (string OppositeName, string LogNumber, string Channel, string Remark) SplitAbcRemainder(string rest)
    {
        var tokens = SplitAbcWords(rest).ToList();
        if (tokens.Count == 0)
        {
            return (string.Empty, string.Empty, string.Empty, string.Empty);
        }

        var logIndex = tokens.FindIndex(IsAbcLogNumber);
        if (logIndex < 0)
        {
            return (CleanAbcPersonalFieldValue(string.Join(' ', tokens)), string.Empty, string.Empty, string.Empty);
        }

        var channelIndex = logIndex + 1;
        return (
            CleanAbcPersonalFieldValue(string.Join(' ', tokens.Take(logIndex))),
            CleanPdfValue(tokens[logIndex]),
            channelIndex < tokens.Count ? CleanPdfValue(tokens[channelIndex]) : string.Empty,
            CleanPdfValue(string.Join(' ', tokens.Skip(channelIndex + 1))));
    }

    private static IReadOnlyList<string> SplitAbcWords(string text)
    {
        return Regex.Split(text.Trim(), @"\s+")
            .Select(CleanAbcPersonalFieldValue)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
    }

    private static string JoinAbcPersonalPositionedCellWords(IEnumerable<PdfTextWord> words)
    {
        return CleanAbcPersonalFieldValue(string.Concat(words
            .OrderBy(item => item.Top)
            .ThenBy(item => item.Left)
            .Select(item => item.Text)));
    }

    private static string CleanAbcPersonalFieldValue(string value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return string.Equals(trimmed, "--", StringComparison.Ordinal)
            ? "--"
            : CleanPdfValue(value);
    }

    private static void SetAbcFlowRaw(FlowRecord record, string columnName, string value)
    {
        var cleaned = CleanAbcPersonalFieldValue(value);
        if (!string.IsNullOrWhiteSpace(cleaned))
        {
            record.ExtraFields[columnName] = cleaned;
        }
    }

    private static bool IsAbcLogNumber(string value)
    {
        return Regex.IsMatch(CleanPdfValue(value), @"^(?:[A-Za-z]\d{9}|\d{10})$");
    }

    private static string NormalizeAbcTradeChannel(string value)
    {
        var channel = CleanPdfValue(value);
        if (string.Equals(channel, "商户资金结算NormalT0", StringComparison.OrdinalIgnoreCase))
        {
            return "商户资金结算N";
        }

        return Regex.IsMatch(channel, @"^360贷款ABCA\d+$")
            ? "360贷款ABCA"
            : channel;
    }

    private static string RemoveAbcHeaderTail(string value)
    {
        var text = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var match = Regex.Match(text, @"(?:^|\s)户名[:：]\s*.*?(?:币种|起止日期|账户|汇钞标识|电子流水号)[:：]");
        if (!match.Success)
        {
            match = Regex.Match(text, @"(?:^|\s)(?:币种|起止日期|账户|汇钞标识|电子流水号)[:：]\s*.*?(?:账户|汇钞标识|电子流水号)[:：]");
        }

        return match.Success ? CleanPdfValue(text[..match.Index]) : text;
    }

    private static string GetAbcHeaderValue(string text, string label)
    {
        var match = Regex.Match(
            text,
            $@"{Regex.Escape(label)}[:：]\s*(?<value>.*?)(?=\s+(?:户名|账户|币种|汇钞标识|起止日期|电子流水号)[:：]|$)");
        return match.Success ? CleanPdfValue(match.Groups["value"].Value) : string.Empty;
    }

    private static bool IsAbcInterestSummary(string summary)
    {
        return summary is "结息" or "利息税";
    }

    private static (string Note, string OppositeName, string OppositeAccount, string OppositeBank) SplitPingAnCounterparty(IReadOnlyList<string> tokens)
    {
        var cleanedTokens = tokens
            .Select(CleanPdfValue)
            .Where(item => !string.IsNullOrWhiteSpace(item) && item != "/")
            .ToList();
        if (cleanedTokens.Count == 0)
        {
            return (string.Empty, string.Empty, string.Empty, string.Empty);
        }

        var originalText = NormalizeCounterpartyText(string.Join(' ', tokens));
        var noteSeparatorIndex = originalText.IndexOf('/');
        if (noteSeparatorIndex > 0 && noteSeparatorIndex < originalText.Length - 1)
        {
            var note = originalText[..noteSeparatorIndex].Trim('/');
            var counterparty = originalText[(noteSeparatorIndex + 1)..].Trim('/');
            var (slashName, slashAccount) = SplitTrailingNameAccount(counterparty);
            return (CleanPdfValue(note), slashName, slashAccount, string.Empty);
        }

        if (cleanedTokens.Count > 1 && IsPingAnNoteToken(cleanedTokens[0]))
        {
            var note = CleanPdfValue(cleanedTokens[0]);
            var counterparty = NormalizeCounterpartyText(string.Join(' ', cleanedTokens.Skip(1)));
            var (name, account) = SplitTrailingNameAccount(counterparty);
            return (note, name, account, string.Empty);
        }

        var lastPair = SplitTrailingNameAccount(NormalizeCounterpartyText(cleanedTokens[^1]));
        if (!string.IsNullOrWhiteSpace(lastPair.Account) && cleanedTokens.Count > 1)
        {
            return (
                CollapseChineseSeparatedWords(string.Join(' ', cleanedTokens.Take(cleanedTokens.Count - 1))),
                lastPair.Name,
                lastPair.Account,
                string.Empty);
        }

        var allCounterparty = NormalizeCounterpartyText(string.Join(' ', cleanedTokens));
        var (fullName, fullAccount) = SplitTrailingNameAccount(allCounterparty);
        return (string.Empty, fullName, fullAccount, string.Empty);
    }

    private readonly record struct PingAnCounterpartyInformation(
        string CounterpartyBank,
        string AccountName,
        string SecondaryMerchantName,
        string AccountNumber)
    {
        public static PingAnCounterpartyInformation Empty { get; } = new(
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty);
    }

    private static bool IsPingAnInterestSummary(string summary)
    {
        return CleanPdfValue(summary).Contains("利息", StringComparison.Ordinal);
    }

    private static string BuildPingAnCounterpartyText(
        string counterpartyBank,
        string accountName,
        string accountNumber)
    {
        return string.Join(
            '-',
            new[] { counterpartyBank, accountName, accountNumber }
                .Select(CleanPdfValue)
                .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static PingAnCounterpartyInformation SplitPingAnCounterpartyInformation(string value)
    {
        var normalized = NormalizeCounterpartyText(value).Trim('/');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return PingAnCounterpartyInformation.Empty;
        }

        var (nameText, accountNumber) = SplitTrailingNameAccount(normalized);
        if (string.IsNullOrWhiteSpace(accountNumber))
        {
            return new PingAnCounterpartyInformation(
                CleanPdfValue(nameText),
                string.Empty,
                string.Empty,
                string.Empty);
        }

        var names = nameText
            .Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(CleanPdfValue)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();

        if (names.Count == 0)
        {
            return new PingAnCounterpartyInformation(
                string.Empty,
                string.Empty,
                string.Empty,
                accountNumber);
        }

        var counterpartyBank = names[0];
        var accountName = names.Count > 1
            ? string.Join('-', names.Skip(1))
            : string.Empty;
        var secondaryMerchantName = names.Count > 2
            ? string.Join('-', names.Skip(2))
            : string.Empty;

        return new PingAnCounterpartyInformation(
            counterpartyBank,
            accountName,
            secondaryMerchantName,
            accountNumber);
    }

    private static bool IsPingAnNoteToken(string value)
    {
        return value is "抖音支付" or "财付通" or "支付宝" or "批量还款" or "支付-协议支付" or "支付-退货交易";
    }

    private static (string OppositeName, string OppositeAccount, string Summary) SplitSpdbCounterparty(
        string afterAmount,
        IReadOnlyList<string> afterLines)
    {
        var nameParts = new List<string>();
        var accountParts = new List<string>();
        var summaryParts = new List<string>();
        var accountStarted = false;
        var summaryStarted = false;

        AddSpdbCounterpartySegment(afterAmount);
        foreach (var line in afterLines)
        {
            AddSpdbCounterpartySegment(line);
        }

        return (
            CollapseChineseSeparatedWords(string.Join(' ', nameParts)),
            CleanPdfValue(string.Concat(accountParts)),
            CollapseChineseSeparatedWords(string.Join(' ', summaryParts)));

        void AddSpdbCounterpartySegment(string raw)
        {
            var segment = CleanPdfValue(raw);
            if (string.IsNullOrWhiteSpace(segment))
            {
                return;
            }

            if (summaryStarted)
            {
                summaryParts.Add(segment);
                return;
            }

            var inlineAccountMatch = Regex.Match(segment, @"^(?<name>.+?)\s+(?<account>\d{3,})$");
            if (!accountStarted && inlineAccountMatch.Success)
            {
                nameParts.Add(inlineAccountMatch.Groups["name"].Value);
                accountParts.Add(inlineAccountMatch.Groups["account"].Value);
                accountStarted = true;
                return;
            }

            if (Regex.IsMatch(segment, @"^\d+$"))
            {
                accountParts.Add(segment);
                accountStarted = true;
                return;
            }

            if (accountStarted)
            {
                summaryParts.Add(segment);
                summaryStarted = true;
                return;
            }

            nameParts.Add(segment);
        }
    }

    private static string NormalizeCounterpartyText(string value)
    {
        return CollapseChineseSeparatedWords(value).Trim('-', '/');
    }

    private static (string Name, string Account) SplitTrailingNameAccount(string value)
    {
        var text = NormalizeCounterpartyText(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty);
        }

        var hyphenMatch = Regex.Match(text, @"^(?<name>.+)-(?<account>[0-9A-Za-z]{5,})$");
        if (hyphenMatch.Success)
        {
            return (
                CleanPdfValue(hyphenMatch.Groups["name"].Value.Trim('-', '/')),
                CleanPdfValue(hyphenMatch.Groups["account"].Value));
        }

        var spaceMatch = Regex.Match(text, @"^(?<name>.+?)\s+(?<account>[0-9A-Za-z]{5,})$");
        if (spaceMatch.Success)
        {
            return (
                CleanPdfValue(spaceMatch.Groups["name"].Value.Trim('-', '/')),
                CleanPdfValue(spaceMatch.Groups["account"].Value));
        }

        return (CleanPdfValue(text.Trim('-', '/')), string.Empty);
    }

    private static (string Usage, string OppositeName, string OppositeAccount, string OppositeBank) SplitCibTail(
        string tail,
        string summary)
    {
        var tokens = SplitWords(tail).ToList();
        if (tokens.Count == 0)
        {
            return (string.Empty, string.Empty, string.Empty, string.Empty);
        }

        var accountIndex = FindLastCibCounterpartyAccountIndex(tokens);
        if (accountIndex < 0)
        {
            // Counter-withdrawal/deposit rows have no counterparty account. Their
            // final two cells are still explicit: counterparty name = 现金 and
            // counterparty bank = 兴业银行. Do not merge them into transaction usage.
            if (tokens.Count >= 2
                && tokens[^1].Contains("银行", StringComparison.Ordinal)
                && (summary.Contains("柜员", StringComparison.Ordinal)
                    || summary.Contains("ATM", StringComparison.OrdinalIgnoreCase)))
            {
                return (
                    string.Empty,
                    CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(tokens.Count - 1))),
                    string.Empty,
                    CollapseChineseSeparatedWords(tokens[^1]));
            }

            return (CollapseChineseSeparatedWords(string.Join(' ', tokens)), string.Empty, string.Empty, string.Empty);
        }

        var beforeAccountTokens = tokens.Take(accountIndex).ToList();
        var account = CleanPdfValue(tokens[accountIndex]);
        var bank = CollapseChineseSeparatedWords(string.Join(' ', tokens.Skip(accountIndex + 1)));
        var (usage, name) = SplitCibUsageAndName(beforeAccountTokens);
        return (usage, name, account, bank);
    }

    private static (string TradePlace, string OppositeName, string OppositeAccount, string OppositeBank) SplitCibDetailsTail(
        string tail)
    {
        var tokens = SplitWords(tail).ToList();
        if (tokens.Count == 0)
        {
            return (string.Empty, string.Empty, string.Empty, string.Empty);
        }

        var accountIndex = FindLastCibCounterpartyAccountIndex(tokens);
        var beforeAccount = accountIndex >= 0
            ? CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(accountIndex)))
            : CollapseChineseSeparatedWords(string.Join(' ', tokens));
        var account = accountIndex >= 0 ? CleanPdfValue(tokens[accountIndex]) : string.Empty;
        var bank = accountIndex >= 0
            ? CollapseChineseSeparatedWords(string.Join(' ', tokens.Skip(accountIndex + 1)))
            : string.Empty;
        var (tradePlace, oppositeName) = SplitCibDetailsPlaceAndName(beforeAccount);
        return (tradePlace, oppositeName, account, bank);
    }

    private static (string TradePlace, string OppositeName) SplitCibDetailsPlaceAndName(string value)
    {
        var text = CollapseChineseSeparatedWords(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty);
        }

        if (!text.StartsWith("兴业银行", StringComparison.Ordinal))
        {
            return (string.Empty, text);
        }

        foreach (var suffix in new[] { "专业处理中心", "处理中心" })
        {
            var suffixIndex = text.IndexOf(suffix, StringComparison.Ordinal);
            if (suffixIndex >= 0)
            {
                var placeEnd = suffixIndex + suffix.Length;
                return (text[..placeEnd], text[placeEnd..]);
            }
        }

        foreach (var suffix in new[] { "营业部", "支行", "分行" })
        {
            var suffixIndex = text.IndexOf(suffix, StringComparison.Ordinal);
            if (suffixIndex >= 0)
            {
                var placeEnd = suffixIndex + suffix.Length;
                return (text[..placeEnd], text[placeEnd..]);
            }
        }

        return (text, string.Empty);
    }

    private static (string Usage, string Name) SplitCibUsageAndName(IReadOnlyList<string> tokens)
    {
        var cleanedTokens = tokens
            .Select(CleanPdfValue)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
        var combined = CollapseChineseSeparatedWords(string.Join(' ', cleanedTokens));
        var knownSplit = SplitCibUsageAndName(combined);
        if (!string.IsNullOrWhiteSpace(knownSplit.Usage))
        {
            return knownSplit;
        }

        if (cleanedTokens.Count >= 2)
        {
            var firstToken = CollapseChineseSeparatedWords(cleanedTokens[0]);
            if (IsKnownCibUsage(firstToken))
            {
                return (
                    firstToken,
                    CollapseChineseSeparatedWords(string.Join(' ', cleanedTokens.Skip(1))));
            }

            // Long company names are frequently wrapped exactly at the boundary
            // between Usage and Counterparty Name. When the first fragment is not
            // a genuine usage value, the complete pre-account text is the name.
            return (string.Empty, combined);
        }

        return knownSplit;
    }

    private static bool IsKnownCibUsage(string value)
    {
        var text = CollapseChineseSeparatedWords(value);
        return text is "货款" or "转账" or "借款" or "还款" or "工资" or "现金"
            || text.Contains("二维码付款", StringComparison.Ordinal)
            || text.Contains("红包", StringComparison.Ordinal)
            || text.Contains("手续费", StringComparison.Ordinal)
            || text.Contains("退款", StringComparison.Ordinal);
    }

    private static (string Usage, string Name) SplitCibUsageAndName(string value)
    {
        var text = CollapseChineseSeparatedWords(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, string.Empty);
        }

        // Some Industrial Bank rows contain the same value in the adjacent
        // "Transaction Usage" and "Counterparty's Account Name" columns.
        // PDF text extraction places both cells consecutively, and collapsing
        // the cell whitespace makes them look like one duplicated name.
        if (text.Length % 2 == 0)
        {
            var halfLength = text.Length / 2;
            var firstHalf = text[..halfLength];
            if (string.Equals(firstHalf, text[halfLength..], StringComparison.Ordinal))
            {
                var repeatedValue = CleanPdfValue(firstHalf);
                return (repeatedValue, repeatedValue);
            }
        }

        foreach (var cue in new[] { "扫码支付收单资金汇总清算", "收单手续费费用", "精灵信使服务收入" })
        {
            var cueIndex = text.LastIndexOf(cue, StringComparison.Ordinal);
            if (cueIndex > 0)
            {
                return (
                    CleanPdfValue(text[..cueIndex]),
                    CleanPdfValue(text[cueIndex..]));
            }
        }

        return (string.Empty, text);
    }

    private static (string OppositeName, string OppositeAccount, string Summary) SplitEverbrightTail(string tail)
    {
        var tokens = SplitWords(tail).ToList();
        var accountIndex = FindFirstCounterpartyAccountIndex(tokens);
        if (accountIndex < 0)
        {
            return (string.Empty, string.Empty, CollapseChineseSeparatedWords(string.Join(' ', tokens)));
        }

        return (
            CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(accountIndex))),
            CleanPdfValue(tokens[accountIndex]),
            CollapseChineseSeparatedWords(string.Join(' ', tokens.Skip(accountIndex + 1))));
    }

    private static (string OppositeName, string OppositeAccount, string MerchantName, string Summary, string Remark) SplitCgbTail(IEnumerable<string> segments)
    {
        var tokens = segments.SelectMany(SplitWords).ToList();
        var accountIndex = FindFirstCounterpartyAccountIndex(tokens);
        if (accountIndex < 0)
        {
            var text = CollapseChineseSeparatedWords(string.Join(' ', tokens));
            return (string.Empty, string.Empty, string.Empty, text, string.Empty);
        }

        var oppositeName = CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(accountIndex)));
        var oppositeAccount = CleanPdfValue(tokens[accountIndex]);
        var afterAccount = tokens.Skip(accountIndex + 1).ToList();
        var summaryIndex = afterAccount.FindIndex(IsCgbSummaryToken);
        if (summaryIndex < 0)
        {
            return (
                oppositeName,
                oppositeAccount,
                CollapseChineseSeparatedWords(string.Join(' ', afterAccount)),
                string.Empty,
                string.Empty);
        }

        return (
            oppositeName,
            oppositeAccount,
            CollapseChineseSeparatedWords(string.Join(' ', afterAccount.Take(summaryIndex))),
            CleanPdfValue(afterAccount[summaryIndex]),
            CollapseChineseSeparatedWords(string.Join(' ', afterAccount.Skip(summaryIndex + 1))));
    }

    private static bool IsCgbSummaryToken(string value)
    {
        return value is "银联入账" or "入金" or "网银入账" or "快捷支付" or "结息转入"
            or "行内转入" or "行内转出" or "转账" or "消费" or "退货"
            or "转账存入" or "转账支出" or "存款结息";
    }

    private static (string TradeUnit, string OppositeName, string OppositeAccount, string OppositeBank, string Remark) SplitHuaxiaTail(string tail)
    {
        var tokens = SplitWords(tail).ToList();
        var accountIndex = FindFirstCounterpartyAccountIndex(tokens);
        if (accountIndex < 0)
        {
            return (string.Empty, CollapseChineseSeparatedWords(string.Join(' ', tokens)), string.Empty, string.Empty, string.Empty);
        }

        var (tradeUnit, oppositeName) = SplitHuaxiaUnitAndName(tokens.Take(accountIndex).ToList());
        var (oppositeBank, remark) = SplitHuaxiaBankAndRemark(tokens.Skip(accountIndex + 1).ToList());
        return (tradeUnit, oppositeName, CleanPdfValue(tokens[accountIndex]), oppositeBank, remark);
    }

    private static (string TradeUnit, string OppositeName) SplitHuaxiaUnitAndName(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0)
        {
            return (string.Empty, string.Empty);
        }

        var markerIndex = -1;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (IsHuaxiaTradeUnitEndToken(tokens[index]))
            {
                markerIndex = index;
            }
        }

        if (markerIndex >= 0 && markerIndex < tokens.Count - 1)
        {
            return (
                CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(markerIndex + 1))),
                CollapseChineseSeparatedWords(string.Join(' ', tokens.Skip(markerIndex + 1))));
        }

        return (string.Empty, CollapseChineseSeparatedWords(string.Join(' ', tokens)));
    }

    private static bool IsHuaxiaTradeUnitEndToken(string value)
    {
        return value.Contains("支行", StringComparison.Ordinal)
            || value.Contains("分行", StringComparison.Ordinal)
            || value.Contains("营业部", StringComparison.Ordinal)
            || value.Contains("清算业务组", StringComparison.Ordinal);
    }

    private static (string OppositeBank, string Remark) SplitHuaxiaBankAndRemark(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0)
        {
            return (string.Empty, string.Empty);
        }

        var cueIndex = -1;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (IsHuaxiaRemarkToken(tokens[index]))
            {
                cueIndex = index;
                break;
            }
        }

        if (cueIndex >= 0)
        {
            return (
                CollapseChineseSeparatedWords(string.Join(' ', tokens.Take(cueIndex))),
                CollapseChineseSeparatedWords(string.Join(' ', tokens.Skip(cueIndex))));
        }

        return (CollapseChineseSeparatedWords(string.Join(' ', tokens)), string.Empty);
    }

    private static bool IsHuaxiaRemarkToken(string value)
    {
        return value is "跨行转出" or "转账" or "银联无卡支付" or "网联平台协议支付业务";
    }

    private static bool IsWechatDirectionToken(string value)
    {
        return value is "收入" or "支出" or "其他" or "其它" or "不计收支";
    }

    private static bool TryResolveWechatMoneyDirection(
        WechatPdfDirectionRuleSet directionRules,
        string tradeType,
        string sourceDirection,
        out string direction)
    {
        direction = CleanPdfValue(sourceDirection);
        if (direction is "收入" or "支出")
        {
            return true;
        }

        return direction is "其他" or "其它"
            && directionRules.TryResolve(tradeType, out direction);
    }

    private static (string Counterparty, string MerchantOrder) SplitWechatCounterpartyAndMerchant(IReadOnlyList<string> tokens)
    {
        var cleanedTokens = SplitEmbeddedWechatMerchantOrderTokens(tokens)
            .Select(CleanPdfValue)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
        if (cleanedTokens.Count == 0)
        {
            return (string.Empty, string.Empty);
        }

        var slashIndex = cleanedTokens.IndexOf("/");
        if (slashIndex >= 0)
        {
            return (
                CollapseChineseSeparatedWords(string.Join(' ', cleanedTokens.Take(slashIndex))),
                "/");
        }

        var merchantStart = cleanedTokens.FindIndex(IsWechatMerchantOrderStart);
        if (merchantStart <= 0)
        {
            return (CollapseChineseSeparatedWords(string.Join(' ', cleanedTokens)), string.Empty);
        }

        var merchantTokens = cleanedTokens
            .Skip(merchantStart)
            .TakeWhile(IsWechatMerchantOrderToken)
            .ToList();

        return (
            CollapseChineseSeparatedWords(string.Join(' ', cleanedTokens.Take(merchantStart))),
            string.Concat(merchantTokens));
    }

    private static bool IsWechatMerchantOrderToken(string value)
    {
        var text = CleanPdfValue(value);
        return text == "/" || Regex.IsMatch(text, @"^[A-Za-z0-9][A-Za-z0-9_./-]*$");
    }

    private static bool IsWechatMerchantOrderStart(string value)
    {
        var text = CleanPdfValue(value);
        return Regex.IsMatch(text, @"^\d{8,}$")
            || Regex.IsMatch(text, @"^\d{8}[A-Za-z_./-][A-Za-z0-9_./-]*$")
            || Regex.IsMatch(text, @"^[A-Za-z]{1,8}\d{8,}[A-Za-z0-9_./-]*$")
            || Regex.IsMatch(text, @"^\d{1,7}[A-Za-z]{1,8}\d{6,}[A-Za-z0-9_./-]*$")
            || (Regex.IsMatch(text, @"^[A-Za-z0-9_./-]+$")
                && text.Any(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
                && text.Count(char.IsDigit) >= 8);
    }

    private static IReadOnlyList<string> SplitEmbeddedWechatMerchantOrderTokens(IReadOnlyList<string> tokens)
    {
        var result = new List<string>(tokens.Count + 1);
        foreach (var token in tokens)
        {
            var text = CleanPdfValue(token);
            var merchantStart = FindEmbeddedWechatMerchantOrderStart(text);
            if (merchantStart <= 0)
            {
                result.Add(text);
                continue;
            }

            result.Add(text[..merchantStart]);
            result.Add(text[merchantStart..]);
        }

        return result;
    }

    private static int FindEmbeddedWechatMerchantOrderStart(string value)
    {
        for (var index = 1; index < value.Length; index++)
        {
            if (!Regex.IsMatch(value[..index], @"[\u4e00-\u9fff]") || !IsWechatMerchantOrderStart(value[index..]))
            {
                continue;
            }

            return index;
        }

        return -1;
    }

    private static (string Counterparty, string Product) SplitAlipayCounterpartyAndProduct(string firstRest, IEnumerable<string> continuationLines)
    {
        var firstTokens = SplitWords(firstRest).ToList();
        if (firstTokens.Count == 0)
        {
            return (string.Empty, CollapseChineseSeparatedWords(string.Join(' ', continuationLines)));
        }

        var counterpartyParts = new List<string> { firstTokens[0] };
        var productParts = new List<string>();
        if (firstTokens.Count > 1)
        {
            productParts.Add(string.Join(' ', firstTokens.Skip(1)));
        }

        foreach (var line in continuationLines.Where(item => !string.IsNullOrWhiteSpace(item)))
        {
            if (ShouldAppendAlipayCounterparty(counterpartyParts, productParts, line))
            {
                counterpartyParts.Add(line);
            }
            else
            {
                productParts.Add(line);
            }
        }

        return (
            CollapseChineseSeparatedWords(string.Join(' ', counterpartyParts)),
            CollapseChineseSeparatedWords(string.Join(' ', productParts)));
    }

    private static bool TryParseSingleLineAlipayRecord(
        IReadOnlyList<string> lines,
        Bank bank,
        BankUser user,
        out FlowRecord record)
    {
        record = new FlowRecord();
        if (lines.Count is 0 or > 18)
        {
            return false;
        }

        var tokens = SplitWords(string.Join(' ', lines)).ToList();
        if (tokens.Count < 8 || !TryGetAlipayCompactDirection(tokens, out var direction, out var cursor))
        {
            return false;
        }

        var dateIndex = FindAlipayCompactDateIndex(tokens);
        if (dateIndex < 0 || dateIndex + 1 >= tokens.Count || !AlipayTimeRegex().IsMatch(tokens[dateIndex + 1]))
        {
            return false;
        }

        var amountIndex = FindAlipayCompactAmountIndex(tokens, cursor, dateIndex);
        if (amountIndex <= cursor || amountIndex + 1 >= dateIndex)
        {
            return false;
        }

        var beforePayment = tokens.Skip(cursor).Take(amountIndex - cursor).ToList();
        if (beforePayment.Count == 0)
        {
            return false;
        }

        var (counterparty, product, paymentMethod) = SplitAlipayCompactBeforeAmount(beforePayment);
        var orderParts = tokens.Skip(amountIndex + 1).Take(dateIndex - amountIndex - 1).ToList();
        var (tradeOrder, merchantOrder) = SplitAlipayOrderParts(orderParts);
        var parsedAmount = ParseDoubleOrNull(tokens[amountIndex]);
        var signedAmount = ApplyPaymentDirection(parsedAmount, direction);

        record.BankId = bank.Id;
        record.BankUserId = user.Id;
        record.Account = FirstNotBlank(user.AccountNo, user.CardNo);
        record.AccountTime = ParseDateTimeOrNull($"{tokens[dateIndex]} {tokens[dateIndex + 1]}");
        record.SerialNum = tradeOrder;
        record.ProductBrief = product;
        record.ProductName = product;
        record.TradeChannel = paymentMethod;
        record.CashCheck = paymentMethod;
        record.OppositeUsername = counterparty;
        record.MerchantName = merchantOrder;
        record.TradeMoney = signedAmount;
        record.IncomeAttribute = direction;
        record.IncomeFlag = direction;
        record.Usage = direction;
        ApplySignedAmountColumns(record, signedAmount);

        if (direction == "不计收支")
        {
            record.CreditAmount = null;
            record.DebitAmount = null;
            record.IncomeAttribute = direction;
            record.IncomeFlag = direction;
        }

        SetFlowRaw(record, "商品说明", record.ProductBrief);
        SetFlowRaw(record, "交易单号", record.SerialNum);
        SetFlowRaw(record, "流水号", record.SerialNum);
        SetFlowRaw(record, "时间", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? $"{tokens[dateIndex]} {tokens[dateIndex + 1]}");
        SetFlowRaw(record, "交易时间", record.AccountTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? $"{tokens[dateIndex]} {tokens[dateIndex + 1]}");
        SetFlowRaw(record, "收入", direction == "收入" ? tokens[amountIndex] : string.Empty);
        SetFlowRaw(record, "支出", direction == "支出" ? tokens[amountIndex] : string.Empty);
        SetFlowRaw(record, "金额", tokens[amountIndex]);
        SetFlowRaw(record, "资金渠道", record.TradeChannel);
        SetFlowRaw(record, "收/付款方式", record.TradeChannel);
        SetFlowRaw(record, "交易对方", record.OppositeUsername);
        SetFlowRaw(record, "收支", direction);
        SetFlowRaw(record, "支付宝分类", direction);
        return true;
    }

    private static bool TryGetAlipayCompactDirection(IReadOnlyList<string> tokens, out string direction, out int cursor)
    {
        direction = string.Empty;
        cursor = 0;
        if (tokens.Count == 0)
        {
            return false;
        }

        if (tokens[0] is "收入" or "支出" or "不计收支")
        {
            direction = tokens[0];
            cursor = 1;
            return true;
        }

        if (tokens.Count > 1 && tokens[0] == "不计" && tokens[1] == "收支")
        {
            direction = "不计收支";
            cursor = 2;
            return true;
        }

        return false;
    }

    private static int FindAlipayCompactDateIndex(IReadOnlyList<string> tokens)
    {
        for (var index = tokens.Count - 2; index >= 0; index--)
        {
            if (AlipayDateRegex().IsMatch(tokens[index])
                && AlipayTimeRegex().IsMatch(tokens[index + 1]))
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindAlipayCompactAmountIndex(IReadOnlyList<string> tokens, int startIndex, int endIndex)
    {
        for (var index = endIndex - 1; index >= Math.Max(0, startIndex); index--)
        {
            if (AlipayAmountRegex().IsMatch(tokens[index]))
            {
                return index;
            }
        }

        return -1;
    }

    private static (string Counterparty, string Product, string PaymentMethod) SplitAlipayCompactBeforeAmount(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0)
        {
            return (string.Empty, string.Empty, string.Empty);
        }

        var paymentStart = FindAlipayCompactPaymentStartIndex(tokens);
        if (paymentStart < 0 && tokens.Count > 1)
        {
            paymentStart = tokens.Count - 1;
        }

        var detailTokens = paymentStart < 0
            ? tokens.ToList()
            : tokens.Take(paymentStart).ToList();
        var paymentTokens = paymentStart < 0
            ? new List<string>()
            : tokens.Skip(paymentStart).ToList();

        if (detailTokens.Count == 0 && paymentTokens.Count > 0)
        {
            detailTokens.Add(paymentTokens[0]);
            paymentTokens.RemoveAt(0);
        }

        var (counterparty, product) = SplitAlipayCounterpartyAndProduct(
            detailTokens[0],
            detailTokens.Skip(1));

        return (
            counterparty,
            product,
            CollapseChineseSeparatedWords(string.Join(' ', paymentTokens)));
    }

    private static int FindAlipayCompactPaymentStartIndex(IReadOnlyList<string> tokens)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            if (IsAlipayPaymentStartToken(tokens[index]))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsAlipayPaymentStartToken(string value)
    {
        var text = CleanPdfValue(value);
        return text.Contains("账户余额", StringComparison.Ordinal)
            || text.Contains("余额宝", StringComparison.Ordinal)
            || text.Contains("花呗", StringComparison.Ordinal)
            || text.Contains("银行储蓄", StringComparison.Ordinal)
            || text.Contains("银行信用", StringComparison.Ordinal)
            || text.Contains("储蓄卡", StringComparison.Ordinal)
            || text.Contains("信用卡", StringComparison.Ordinal)
            || text.Contains("银行卡", StringComparison.Ordinal);
    }

    private static bool ShouldAppendAlipayCounterparty(IReadOnlyList<string> counterpartyParts, IReadOnlyList<string> productParts, string line)
    {
        if (productParts.Count > 0)
        {
            return false;
        }

        var current = CollapseChineseSeparatedWords(string.Join(' ', counterpartyParts));
        var value = CleanPdfValue(line);
        if ((current.EndsWith("资金担保", StringComparison.Ordinal) && value == "户")
            || (current.EndsWith("公", StringComparison.Ordinal) && value == "司")
            || (current.EndsWith("有限公", StringComparison.Ordinal) && value == "司"))
        {
            return true;
        }

        return !current.EndsWith("公司", StringComparison.Ordinal)
            && (value.Contains("公司", StringComparison.Ordinal)
                || value.Contains("有限公司", StringComparison.Ordinal)
                || value.Contains("分公司", StringComparison.Ordinal)
                || value.Contains("商务", StringComparison.Ordinal)
                || value.Contains("科技", StringComparison.Ordinal));
    }

    private static int FindAlipayDateLineIndex(IReadOnlyList<string> lines)
    {
        for (var index = lines.Count - 2; index >= 0; index--)
        {
            if (AlipayDateRegex().IsMatch(lines[index])
                && AlipayTimeRegex().IsMatch(lines[index + 1]))
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindAlipayAmountLineIndex(IReadOnlyList<string> lines, int startIndex, int endIndex)
    {
        for (var index = Math.Max(0, startIndex); index < endIndex; index++)
        {
            if (AlipayAmountLineRegex().IsMatch(lines[index]))
            {
                return index;
            }
        }

        return -1;
    }

    private static (string TradeOrder, string MerchantOrder) SplitAlipayOrderParts(IReadOnlyList<string> parts)
    {
        var cleanedParts = parts
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();
        if (cleanedParts.Count == 0)
        {
            return (string.Empty, string.Empty);
        }

        var merchantStart = cleanedParts.FindIndex(IsAlipayMerchantOrderStart);
        if (merchantStart < 0)
        {
            return (string.Concat(cleanedParts), string.Empty);
        }

        return (
            string.Concat(cleanedParts.Take(merchantStart)),
            string.Concat(cleanedParts.Skip(merchantStart)));
    }

    private static bool IsAlipayMerchantOrderStart(string value)
    {
        return value.StartsWith("T", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("C-", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("F-", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("NGF", StringComparison.OrdinalIgnoreCase);
    }

    private static double? ApplyPaymentDirection(double? amount, string direction)
    {
        if (!amount.HasValue)
        {
            return null;
        }

        return direction switch
        {
            "支出" => 0 - Math.Abs(amount.Value),
            "收入" => Math.Abs(amount.Value),
            _ => Math.Abs(amount.Value)
        };
    }

    private static int FindFirstCounterpartyAccountIndex(IReadOnlyList<string> tokens)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            if (IsCounterpartyAccountToken(tokens[index]))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsCounterpartyAccountToken(string token)
    {
        var plain = CleanPdfValue(token)
            .Replace("*", string.Empty, StringComparison.Ordinal)
            .Replace("/", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        return plain.Length >= 6 && Regex.IsMatch(CleanPdfValue(token), @"^[0-9A-Za-z*\/-]+$");
    }

    private static string CollapseChineseSeparatedWords(string value)
    {
        var text = CleanPdfValue(value);
        var firstSpace = text.IndexOf(' ');
        if (firstSpace < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        builder.Append(text, 0, firstSpace);
        for (var index = firstSpace; index < text.Length; index++)
        {
            var character = text[index];
            if (character != ' ')
            {
                builder.Append(character);
                continue;
            }

            var previous = builder.Length > 0 ? builder[^1] : '\0';
            var next = index + 1 < text.Length ? text[index + 1] : '\0';
            if ((IsCjkCharacter(previous) && IsCjkCharacter(next))
                || (char.IsDigit(previous) && char.IsDigit(next))
                || previous is '-' or '/'
                || next is '-' or '/')
            {
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static bool IsCjkCharacter(char value)
    {
        return value is >= '\u4e00' and <= '\u9fff';
    }

    private static string NormalizeBrokenDateTime(string value)
    {
        var text = CleanPdfValue(value);
        var match = Regex.Match(text, @"^(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>[\d.:]+)$");
        if (!match.Success)
        {
            return text;
        }

        var digits = Regex.Replace(match.Groups["time"].Value, @"\D", string.Empty);
        if (digits.Length < 6)
        {
            return text;
        }

        return $"{match.Groups["date"].Value} {digits[..2]}:{digits.Substring(2, 2)}:{digits.Substring(4, 2)}";
    }

    private static void FillMissingPdfRecordTimes(IList<FlowRecord> records, Bank bank)
    {
        if (string.Equals(bank.Name, "农行", StringComparison.Ordinal)
            || string.Equals(bank.Name, "招行", StringComparison.Ordinal)
            || string.Equals(bank.Name, "建行对公", StringComparison.Ordinal))
        {
            // Personal ABC rows can omit time selectively, personal CMB statements
            // contain no transaction-time column, and the CCB corporate paper ledger
            // contains dates only. Preserve the source state as midnight instead of
            // fabricating deterministic times.
            return;
        }

        var sourceDates = records
            .Where(record => record.AccountTime.HasValue)
            .Select(record => record.AccountTime!.Value.Date)
            .ToList();
        var firstDifferentDate = sourceDates
            .Skip(1)
            .FirstOrDefault(date => date != sourceDates.FirstOrDefault());
        var sourceIsDescending = firstDifferentDate != default
            ? sourceDates[0] > firstDifferentDate
            : string.Equals(bank.Name, "光大", StringComparison.Ordinal);
        var groups = records
            .Select((record, index) => new { record, index })
            .Where(item => item.record.AccountTime.HasValue && item.record.AccountTime.Value.TimeOfDay == TimeSpan.Zero)
            .GroupBy(item => item.record.AccountTime!.Value.Date)
            .OrderBy(group => group.Key);

        foreach (var group in groups)
        {
            var items = group.OrderBy(item => item.index).ToList();
            var seconds = CreateSortedRandomSeconds(bank.Name, group.Key, items.Count, sourceIsDescending);
            for (var index = 0; index < items.Count; index++)
            {
                var accountTime = group.Key.AddSeconds(seconds[index]);
                items[index].record.AccountTime = accountTime;
                SetGeneratedRecordTimeRawFields(items[index].record, accountTime);
            }
        }
    }

    private static IReadOnlyList<int> CreateSortedRandomSeconds(
        string bankName,
        DateTime date,
        int count,
        bool sourceIsDescending)
    {
        const int startSecond = 8 * 60 * 60;
        const int endSecond = 21 * 60 * 60;
        var random = new Random(CreateStableTimeSeed(bankName, date, count));
        var seconds = Enumerable.Range(0, count)
            .Select(_ => random.Next(startSecond, endSecond + 1))
            .OrderBy(second => second)
            .ToList();
        if (sourceIsDescending)
        {
            seconds.Reverse();
        }

        return seconds;
    }

    private static int CreateStableTimeSeed(string bankName, DateTime date, int count)
    {
        unchecked
        {
            var seed = 17;
            var text = $"{bankName}|{date:yyyyMMdd}|{count}";
            foreach (var character in text)
            {
                seed = (seed * 31) + character;
            }

            return seed;
        }
    }

    private static void SetGeneratedRecordTimeRawFields(FlowRecord record, DateTime accountTime)
    {
        var text = accountTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        SetFlowRaw(record, "日期", text);
        SetFlowRaw(record, "时间", text);
        SetFlowRaw(record, "交易日期", text);
        SetFlowRaw(record, "交易时间", text);
        SetFlowRaw(record, "记账日期", text);
        SetFlowRaw(record, "记账时间", text);
        SetFlowRaw(record, "记帐日期", text);
        SetFlowRaw(record, "记帐时间", text);
    }

    private static void InferCiticMoneyDirections(IList<FlowRecord> records)
    {
        double? previousBalance = null;
        foreach (var record in records)
        {
            if (!record.TradeMoney.HasValue)
            {
                previousBalance = record.Balance ?? previousBalance;
                continue;
            }

            var amount = Math.Abs(record.TradeMoney.Value);
            var signedAmount = amount;
            if (previousBalance.HasValue && record.Balance.HasValue)
            {
                var delta = Math.Round(record.Balance.Value - previousBalance.Value, 2, MidpointRounding.AwayFromZero);
                if (Math.Abs(Math.Abs(delta) - amount) <= 0.02)
                {
                    signedAmount = delta;
                }
            }
            else if (record.Balance.HasValue && Math.Abs(record.Balance.Value - amount) <= 0.02)
            {
                signedAmount = amount;
            }

            record.TradeMoney = signedAmount;
            ApplySignedAmountColumns(record, signedAmount);
            SetFlowRaw(record, "支取金额", signedAmount < 0 ? FormatMoney(Math.Abs(signedAmount)) : string.Empty);
            SetFlowRaw(record, "支出金额", signedAmount < 0 ? FormatMoney(Math.Abs(signedAmount)) : string.Empty);
            SetFlowRaw(record, "存入金额", signedAmount > 0 ? FormatMoney(signedAmount) : string.Empty);
            SetFlowRaw(record, "收入金额", signedAmount > 0 ? FormatMoney(signedAmount) : string.Empty);
            previousBalance = record.Balance ?? previousBalance;
        }
    }

    private static void InferDescendingBalanceMoneyDirections(IList<FlowRecord> records)
    {
        for (var index = 0; index < records.Count; index++)
        {
            var record = records[index];
            if (!record.TradeMoney.HasValue)
            {
                continue;
            }

            var amount = Math.Abs(record.TradeMoney.Value);
            var signedAmount = amount;
            var nextOlderBalance = index + 1 < records.Count ? records[index + 1].Balance : null;
            if (record.Balance.HasValue && nextOlderBalance.HasValue)
            {
                var delta = Math.Round(record.Balance.Value - nextOlderBalance.Value, 2, MidpointRounding.AwayFromZero);
                if (Math.Abs(Math.Abs(delta) - amount) <= 0.02)
                {
                    signedAmount = delta;
                }
            }
            else if (record.Balance.HasValue && Math.Abs(record.Balance.Value - amount) <= 0.02)
            {
                signedAmount = amount;
            }

            record.TradeMoney = signedAmount;
            ApplySignedAmountColumns(record, signedAmount);
            SetFlowRaw(record, "支出金额", signedAmount < 0 ? FormatMoney(Math.Abs(signedAmount)) : string.Empty);
            SetFlowRaw(record, "存入金额", signedAmount > 0 ? FormatMoney(signedAmount) : string.Empty);
        }
    }

    private static void ApplySignedAmountColumns(FlowRecord record, double? amount)
    {
        if (!amount.HasValue)
        {
            return;
        }

        if (amount.Value > 0)
        {
            record.CreditAmount = Math.Abs(amount.Value);
            record.IncomeAttribute = "收入";
            record.IncomeFlag = "收入";
        }
        else if (amount.Value < 0)
        {
            record.DebitAmount = Math.Abs(amount.Value);
            record.IncomeAttribute = "支出";
            record.IncomeFlag = "支出";
        }
    }

    private static string FormatMoney(double value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static void SetUserNamed(BankUser user, Bank bank, string columnName, string value)
    {
        var cleaned = CleanPdfValue(value);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return;
        }

        var column = FindColumn(bank.Columns, columnName)
            ?? CreateBankUserColumn(columnName);
        if (column is not null)
        {
            PdfImportTabularMapper.SetEntityValue(user, column, cleaned);
        }

        user[columnName] = cleaned;
        SetConfiguredBankUserColumnValue(user, bank, columnName, cleaned);
    }

    private static void SetConfiguredBankUserColumnValue(
        BankUser user,
        Bank bank,
        string columnName,
        string value)
    {
        if (!BankUserColumnCatalog.TryGetColumns(bank.Name, out var configuredColumns))
        {
            return;
        }

        var normalizedName = PdfImportTabularMapper.NormalizeHeader(columnName);
        var columnIndex = Enumerable.Range(0, configuredColumns.Count)
            .FirstOrDefault(index =>
                PdfImportTabularMapper.NormalizeHeader(configuredColumns[index]) == normalizedName,
                -1);
        if (columnIndex < 0)
        {
            return;
        }

        var raw = $"{bank.Name}|{columnIndex}|{configuredColumns[columnIndex]}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        user[$"UserField_{Convert.ToHexString(hash)[..12]}"] = value;
    }

    private static void SetFlowRaw(FlowRecord record, string columnName, string value)
    {
        var cleaned = CleanPdfValue(value);
        if (!string.IsNullOrWhiteSpace(cleaned))
        {
            record.ExtraFields[columnName] = cleaned;
        }
    }

    private static bool GroupContainsMoney(IEnumerable<PdfTextLine> group)
    {
        return group.Any(line => Regex.IsMatch(line.Text, @"\d[\d,]*\.\d{2}"));
    }

    private static ColumnDefinition? FindColumn(IEnumerable<ColumnDefinition> columns, string columnName)
    {
        var normalized = PdfImportTabularMapper.NormalizeHeader(columnName);
        return columns.FirstOrDefault(column =>
            PdfImportTabularMapper.NormalizeHeader(column.Name ?? string.Empty) == normalized);
    }

    private static ColumnDefinition? CreateBankUserColumn(string columnName)
    {
        var (field, type) = ExcelColumnFieldResolver.ResolveBankUserField(columnName);
        if (string.IsNullOrWhiteSpace(field))
        {
            return null;
        }

        return new ColumnDefinition
        {
            Name = columnName,
            Field = field,
            Type = type,
            Width = ExcelColumnFieldResolver.GetBankUserColumnWidth(columnName, type),
            Show = true
        };
    }

    private static void AddParseWarning(PdfImportResult result, IReadOnlyList<PdfTextLine> group, string message)
    {
        if (group.Count == 0 || result.Issues.Count(item => item.Severity == PdfImportIssueSeverity.Warning) >= 20)
        {
            return;
        }

        var line = group[0];
        result.Issues.Add(new PdfImportIssue
        {
            Severity = PdfImportIssueSeverity.Warning,
            PageNumber = line.PageNumber,
            LineNumber = line.LineNumber,
            Message = message,
            RawText = JoinGroupText(group)
        });
    }

    private static string FirstNotBlank(params string?[] values)
    {
        return values.Select(CleanPdfValue).FirstOrDefault(item => !string.IsNullOrWhiteSpace(item)) ?? string.Empty;
    }



    private static PdfImportResult ParseBankUsers(
        string path,
        Bank bank,
        PdfExtractedDocument document,
        bool requireUserData = true)
    {
        var rows = BuildRows(document.Lines);
        var columns = PdfImportTabularMapper.GetBankUserColumns(bank);
        var result = CreateResult(path, bank, PdfImportTarget.BankUsers, document);

        var rowMaps = rows.Select(item => item.Cells).ToList();
        var headerIndex = PdfImportTabularMapper.FindHeaderRow(rowMaps, columns);
        if (headerIndex >= 0)
        {
            var headerRow = rows[headerIndex];
            var importColumns = PdfImportTabularMapper.BuildImportUserColumns(headerRow.Cells, bank).ToList();
            var headerMap = PdfImportTabularMapper.CreateHeaderMap(headerRow.Cells, importColumns, ignoreIdColumn: true);
            foreach (var row in rows.Skip(headerIndex + 1))
            {
                if (!PdfImportTabularMapper.ContainsRowData(row.Cells, headerMap.Keys) || IsFooterLine(row.RawText))
                {
                    continue;
                }

                var user = BankUser.CreateDraft(bank);
                foreach (var (columnIndex, column) in headerMap)
                {
                    if (row.Cells.TryGetValue(columnIndex, out var rawValue))
                    {
                        PdfImportTabularMapper.SetEntityValue(user, column, rawValue);
                    }
                }

                NormalizeImportedUser(user, bank);
                if (HasUsefulUserData(user))
                {
                    result.Users.Add(user);
                }
            }
        }

        if (result.Users.Count == 0)
        {
            var user = BankUser.CreateDraft(bank);
            var matched = ApplyUserInfoFromKeyValues(document.Lines, bank, user);
            NormalizeImportedUser(user, bank);
            if (matched > 0 && HasUsefulUserData(user))
            {
                result.Users.Add(user);
                result.Issues.Add(new PdfImportIssue
                {
                    Severity = PdfImportIssueSeverity.Info,
                    Message = "未识别到用户表格，已按 PDF 中的标签字段生成 1 条用户信息。"
                });
            }
        }

        if (requireUserData && result.Users.Count == 0 && !result.HasBlockingErrors)
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Error,
                Message = "没有识别到可导入的用户信息。请确认 PDF 是文字型，并包含当前银行用户字段表头或标签。"
            });
        }

        return result;
    }

    private static PdfImportResult ParseFlowRecords(
        string path,
        Bank bank,
        BankUser bankUser,
        PdfExtractedDocument document,
        PdfImportTarget target = PdfImportTarget.FlowRecords)
    {
        var rows = BuildRows(document.Lines);
        var columns = PdfImportTabularMapper.GetFlowExportColumns(bank);
        var result = CreateResult(path, bank, target, document, bankUser);

        var rowMaps = rows.Select(item => item.Cells).ToList();
        var headerIndex = PdfImportTabularMapper.FindHeaderRow(rowMaps, columns, searchLimit: 60);
        if (headerIndex < 0)
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Error,
                Message = $"未找到 {bank.Name} 流水明细表头。当前通用解析器会匹配现有导出字段，后续可根据标准 PDF 增加银行专用解析器。",
                RawText = FirstTextPreview(document.Lines)
            });
            return result;
        }

        var headerRow = rows[headerIndex];
        var importColumns = PdfImportTabularMapper.BuildImportFlowColumns(headerRow.Cells, bank).ToList();
        var headerMap = PdfImportTabularMapper.CreateHeaderMap(headerRow.Cells, importColumns, ignoreIdColumn: true);
        var userMatched = ApplyUserInfoFromKeyValues(document.Lines.Where(item => IsBeforeRow(item, headerRow)), bank, bankUser);
        NormalizeImportedUser(bankUser, bank);
        if (userMatched > 0 && HasUsefulUserData(bankUser))
        {
            result.Users.Add(bankUser);
        }

        if (userMatched == 0)
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Info,
                Message = "PDF 表头前未识别到用户信息标签，将保留当前用户资料。"
            });
        }

        var warningCount = 0;
        FlowRecord? previousRecord = null;
        foreach (var row in rows.Skip(headerIndex + 1))
        {
            if (IsFooterLine(row.RawText) || IsRepeatedHeader(row.Cells, headerMap))
            {
                continue;
            }

            if (!PdfImportTabularMapper.ContainsRowData(row.Cells, headerMap.Keys))
            {
                continue;
            }

            var record = new FlowRecord
            {
                BankId = bank.Id,
                BankUserId = bankUser.Id,
                IsDocumentImported = true
            };

            foreach (var (columnIndex, column) in headerMap)
            {
                if (row.Cells.TryGetValue(columnIndex, out var rawValue))
                {
                    PdfImportTabularMapper.SetEntityValue(record, column, rawValue);
                }
            }

            MergeDateAndTimeFromExtraCells(record, row.Cells.Values);
            PdfImportTabularMapper.NormalizeImportedFlowRecord(record, bank, bankUser);

            if (!HasUsefulFlowData(record))
            {
                continue;
            }

            if (!record.AccountTime.HasValue && previousRecord?.AccountTime is { } previousTime)
            {
                record.AccountTime = previousTime;
            }

            if (!record.TradeMoney.HasValue && warningCount < 8)
            {
                result.Issues.Add(new PdfImportIssue
                {
                    Severity = PdfImportIssueSeverity.Warning,
                    PageNumber = row.PageNumber,
                    LineNumber = row.LineNumber,
                    Message = "该行未识别到交易金额，已保留其它字段供预览确认。",
                    RawText = row.RawText
                });
                warningCount++;
            }

            result.FlowRecords.Add(record);
            previousRecord = record;
        }

        FillMissingPdfRecordTimes(result.FlowRecords, bank);
        EnsureSystemGeneratedSerialNumbers(result.FlowRecords, bank, bankUser);
        FlowRecordChronologicalOrder.SortInPlace(result.FlowRecords);
        ReindexFlowRecords(result.FlowRecords);
        if (result.FlowRecords.Count == 0 && !result.HasBlockingErrors)
        {
            result.Issues.Add(new PdfImportIssue
            {
                Severity = PdfImportIssueSeverity.Error,
                PageNumber = headerRow.PageNumber,
                LineNumber = headerRow.LineNumber,
                Message = "已找到流水表头，但没有识别到可导入的流水行。请提供该银行标准 PDF 后补充专用解析规则。",
                RawText = headerRow.RawText
            });
        }

        return result;
    }

    private static void EnsureSystemGeneratedSerialNumbers(
        IEnumerable<FlowRecord> records,
        Bank bank,
        BankUser bankUser)
    {
        if (!string.Equals(bank.Name, "光大对公", StringComparison.Ordinal))
        {
            return;
        }

        var accountNumber = FirstNotBlank(bankUser.AccountNo, bankUser.CardNo);
        foreach (var record in records)
        {
            if (!string.IsNullOrWhiteSpace(FirstNotBlank(record.SerialNum, record.SequenceNum, record.LogNum)))
            {
                continue;
            }

            record.SerialNum = SystemFlowNumberGenerator.CreateEverbrightCorporateSerialNumber(accountNumber);
        }
    }

    private static PdfImportResult CreateResult(
        string path,
        Bank bank,
        PdfImportTarget target,
        PdfExtractedDocument document,
        BankUser? user = null)
    {
        return new PdfImportResult
        {
            SourcePath = path,
            BankName = bank.Name,
            Target = target,
            User = user,
            PageCount = document.PageCount,
            RawTextPreview = BuildRawTextPreview(document.Lines),
            Issues = document.Issues.ToList()
        };
    }

    private static IReadOnlyList<PdfTableRow> BuildRows(IEnumerable<PdfTextLine> lines)
    {
        var rows = new List<PdfTableRow>();
        foreach (var line in lines)
        {
            var cells = SplitTableLine(line.Text);
            if (cells.Count == 0)
            {
                continue;
            }

            rows.Add(new PdfTableRow(
                line.PageNumber,
                line.LineNumber,
                line.Text,
                cells.Select((value, index) => new { value, index })
                    .ToDictionary(item => item.index + 1, item => item.value)));
        }

        return rows;
    }

    private static IReadOnlyList<string> SplitTableLine(string line)
    {
        var normalized = NormalizeLine(line);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return [];
        }

        var cells = Regex.Split(normalized, @"\t+|[|｜]+|\s{2,}|　+")
            .Select(item => item.Trim())
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToList();

        if (cells.Count <= 1 && normalized.Contains(' '))
        {
            cells = Regex.Split(normalized, @"\s+")
                .Select(item => item.Trim())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .ToList();
        }

        return cells.Count == 0 ? [normalized] : cells;
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        return (text ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select(NormalizeLine)
            .Where(item => !string.IsNullOrWhiteSpace(item));
    }

    private static string NormalizeLine(string line)
    {
        return Regex.Replace((line ?? string.Empty).Replace('\u00a0', ' ').Replace('\0', '.').Trim(), @"[ ]{2,}", "  ");
    }

    private static int ApplyUserInfoFromKeyValues(IEnumerable<PdfTextLine> lines, Bank bank, BankUser user)
    {
        var columns = PdfImportTabularMapper.GetBankUserColumns(bank);
        var labels = columns
            .Select(item => item.Name ?? string.Empty)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var matched = 0;

        foreach (var column in columns)
        {
            if (string.IsNullOrWhiteSpace(column.Name))
            {
                continue;
            }

            foreach (var line in lines)
            {
                if (!TryExtractLabeledValue(line.Text, column.Name, labels, out var value))
                {
                    continue;
                }

                PdfImportTabularMapper.SetEntityValue(user, column, value);
                matched++;
                break;
            }
        }

        return matched;
    }

    private static bool TryExtractLabeledValue(
        string line,
        string label,
        IReadOnlyCollection<string> labels,
        out string value)
    {
        value = string.Empty;
        if (string.IsNullOrWhiteSpace(line) || string.IsNullOrWhiteSpace(label))
        {
            return false;
        }

        var index = line.IndexOf(label, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return false;
        }

        var rest = line[(index + label.Length)..].TrimStart(' ', '\t', ':', '：', '-', '—');
        if (string.IsNullOrWhiteSpace(rest))
        {
            return false;
        }

        value = TrimAtNextKnownLabel(rest, labels.Where(item => !string.Equals(item, label, StringComparison.Ordinal)).ToList())
            .Trim(' ', '\t', ':', '：', '-', '—');
        return !string.IsNullOrWhiteSpace(value);
    }

    private static string TrimAtNextKnownLabel(string value, IReadOnlyCollection<string> labels)
    {
        var stopIndex = value.Length;
        foreach (var label in labels)
        {
            var index = value.IndexOf(label, StringComparison.Ordinal);
            if (index > 0 && index < stopIndex)
            {
                stopIndex = index;
            }
        }

        return value[..stopIndex].Trim();
    }

    private static void NormalizeImportedUser(BankUser user, Bank bank)
    {
        PdfImportTabularMapper.NormalizeImportedBankUser(user);
        user.BankId = bank.Id;
        user.BankName = bank.Name;
        if (string.IsNullOrWhiteSpace(user.UserCode))
        {
            user.UserCode = $"{bank.Name}-{DateTime.Now:HHmmss}";
        }

        if (string.IsNullOrWhiteSpace(user.Currency))
        {
            user.Currency = "RMB";
        }

        if (user.OpeningBalance == 0 && user.Balance != 0)
        {
            user.OpeningBalance = user.Balance;
        }

        if (string.IsNullOrWhiteSpace(user.AccountNo) && !string.IsNullOrWhiteSpace(user.CardNo))
        {
            user.AccountNo = user.CardNo.Trim();
        }
    }

    private static bool HasUsefulUserData(BankUser user)
    {
        return !string.IsNullOrWhiteSpace(user.AccountName)
            || !string.IsNullOrWhiteSpace(user.AccountNo)
            || !string.IsNullOrWhiteSpace(user.CardNo)
            || !string.IsNullOrWhiteSpace(user.IdNumber);
    }

    private static void MergeImportedUserInfo(BankUser target, BankUser source)
    {
        target.UserCode = UseImported(source.UserCode, target.UserCode);
        target.AccountName = UseImported(source.AccountName, target.AccountName);
        target.AccountNo = UseImported(source.AccountNo, target.AccountNo);
        target.CardNo = UseImported(source.CardNo, target.CardNo);
        target.IdNumber = UseImported(source.IdNumber, target.IdNumber);
        target.PhoneNumber = UseImported(source.PhoneNumber, target.PhoneNumber);
        target.OpenBranch = UseImported(source.OpenBranch, target.OpenBranch);
        target.Balance = source.Balance != 0 ? source.Balance : target.Balance;
        target.TransactionType = UseImported(source.TransactionType, target.TransactionType);
        target.Currency = UseImported(source.Currency, target.Currency);
        target.ChapterCode = UseImported(source.ChapterCode, target.ChapterCode);
        target.ChapterBranch = UseImported(source.ChapterBranch, target.ChapterBranch);
        target.ShouldPrintSeal = source.ShouldPrintSeal || target.ShouldPrintSeal;
        target.OpeningBalance = source.OpeningBalance != 0 ? source.OpeningBalance : target.OpeningBalance;
        target.AutoCalculateInterest = source.AutoCalculateInterest || target.AutoCalculateInterest;
        target.Remark = UseImported(source.Remark, target.Remark);

        foreach (var item in source.ExtraFields)
        {
            if (!string.IsNullOrWhiteSpace(item.Value))
            {
                target[item.Key] = item.Value;
            }
        }
    }

    private static string UseImported(string imported, string current)
    {
        return string.IsNullOrWhiteSpace(imported) ? current : imported.Trim();
    }

    private static void AddIssueIfMissing(ICollection<PdfImportIssue> issues, PdfImportIssue issue)
    {
        if (issues.Any(item => item.Severity == issue.Severity
            && item.PageNumber == issue.PageNumber
            && item.LineNumber == issue.LineNumber
            && string.Equals(item.Message, issue.Message, StringComparison.Ordinal)
            && string.Equals(item.RawText, issue.RawText, StringComparison.Ordinal)))
        {
            return;
        }

        issues.Add(issue);
    }

    private static bool HasUsefulFlowData(FlowRecord record)
    {
        return record.AccountTime.HasValue
            || record.TradeMoney.HasValue
            || record.CreditAmount.HasValue
            || record.DebitAmount.HasValue
            || record.Balance.HasValue
            || !string.IsNullOrWhiteSpace(record.ProductBrief)
            || !string.IsNullOrWhiteSpace(record.SerialNum)
            || !string.IsNullOrWhiteSpace(record.OppositeAccount)
            || !string.IsNullOrWhiteSpace(record.OppositeUsername);
    }

    private static void MergeDateAndTimeFromExtraCells(FlowRecord record, IEnumerable<string> values)
    {
        if (record.AccountTime.HasValue)
        {
            return;
        }

        var valueList = values.Where(item => !string.IsNullOrWhiteSpace(item)).ToList();
        for (var index = 0; index < valueList.Count - 1; index++)
        {
            var candidate = $"{valueList[index]} {valueList[index + 1]}";
            if (PdfImportTabularMapper.TryParseDateTime(candidate, out var dateTime))
            {
                record.AccountTime = dateTime;
                return;
            }
        }
    }

    private static bool IsFooterLine(string line)
    {
        var normalized = PdfImportTabularMapper.NormalizeHeader(line);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return true;
        }

        return normalized.Contains("合计", StringComparison.Ordinal)
            || normalized.Contains("总计", StringComparison.Ordinal)
            || normalized.Contains("本页小计", StringComparison.Ordinal)
            || normalized.Contains("制表", StringComparison.Ordinal)
            || normalized.Contains("打印时间", StringComparison.Ordinal)
            || normalized.Contains("第页", StringComparison.Ordinal);
    }

    private static bool IsRepeatedHeader(
        IReadOnlyDictionary<int, string> row,
        IReadOnlyDictionary<int, ColumnDefinition> headerMap)
    {
        var matched = 0;
        foreach (var (columnIndex, column) in headerMap)
        {
            if (row.TryGetValue(columnIndex, out var value)
                && PdfImportTabularMapper.NormalizeHeader(value) == PdfImportTabularMapper.NormalizeHeader(column.Name ?? string.Empty))
            {
                matched++;
            }
        }

        return matched >= Math.Min(3, headerMap.Count);
    }

    private static bool IsBeforeRow(PdfTextLine line, PdfTableRow row)
    {
        return line.PageNumber < row.PageNumber
            || (line.PageNumber == row.PageNumber && line.LineNumber < row.LineNumber);
    }

    private static void ReindexFlowRecords(IList<FlowRecord> records)
    {
        for (var index = 0; index < records.Count; index++)
        {
            records[index].Index = index + 1;
        }
    }

    private static string FirstTextPreview(IEnumerable<PdfTextLine> lines)
    {
        return lines.FirstOrDefault()?.Text ?? string.Empty;
    }

    private static string BuildRawTextPreview(IEnumerable<PdfTextLine> lines)
    {
        var builder = new StringBuilder();
        foreach (var line in lines)
        {
            if (builder.Length > 0)
            {
                builder.AppendLine();
            }

            builder.Append(line.Text);
            if (builder.Length >= MaxRawTextPreviewLength)
            {
                break;
            }
        }

        var text = builder.ToString();
        return text.Length <= MaxRawTextPreviewLength ? text : text[..MaxRawTextPreviewLength];
    }

    private sealed class PdfExtractedDocument
    {
        public int PageCount { get; set; }

        public List<PdfTextLine> Lines { get; } = [];

        public List<PdfTextWord> Words { get; } = [];

        public List<PdfTextWord> Characters { get; } = [];

        public List<PdfTableCellBox> TableCells { get; } = [];

        public List<PdfEmbeddedImage> Images { get; } = [];

        public List<PdfImportIssue> Issues { get; } = [];
    }

    private sealed record BankPdfTemplateDefinition(
        string BankName,
        string DisplayName,
        IReadOnlyList<string> RequiredKeywords);

    private sealed record HuaxiaColumnSpec(string Key, double Left, double Right);

    private sealed record HuaxiaPositionedRow(int PageNumber, double Top, Dictionary<string, string> Cells);

    private sealed record PdfPositionedColumnSpec(string Key, double Left, double Right);

    private sealed record PdfPositionedRow(int PageNumber, double Top, Dictionary<string, string> Cells);

    private sealed record CcbCorporateCellRow(int PageNumber, double Top, IReadOnlyList<string> Cells);

    private sealed record PsbcCorporateCellRow(int PageNumber, double Top, IReadOnlyList<string> Cells);

    private sealed record PsbcCorporateHeader(
        string AccountNo,
        string AccountName,
        double IncomeTotal,
        double ExpenseTotal,
        int IncomeCount,
        int ExpenseCount,
        DateTime StartDate,
        DateTime EndDate,
        DateTime ExportTime);

    private sealed record PsbcBinaryMask(int Width, int Height, bool[] Pixels);

    private sealed record PsbcBinaryGlyph(
        int Width,
        int Height,
        bool[] Pixels,
        double SourceAspectRatio,
        int HoleCount);

    private sealed record PsbcGlyphComponent(int Left, int Top, int Right, int Bottom, int PixelCount)
    {
        public int Width => Right - Left + 1;

        public int Height => Bottom - Top + 1;
    }

    private sealed record PdfTextLine(int PageNumber, int LineNumber, string Text);

    private sealed record PdfTextWord(int PageNumber, string Text, double Left, double Right, double Top, double Bottom);

    private sealed record PdfTableCellBox(int PageNumber, double Left, double Right, double Top, double Bottom);

    private sealed record PdfLineSegment(double X1, double Y1, double X2, double Y2);

    private sealed record PdfEmbeddedImage(
        int PageNumber,
        double Left,
        double Right,
        double Top,
        double Bottom,
        int PixelWidth,
        int PixelHeight,
        byte[] PngData);

    private sealed record PdfTableRow(int PageNumber, int LineNumber, string RawText, Dictionary<int, string> Cells);
}
