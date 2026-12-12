using System.Collections;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

namespace SpeedEmulator.Repositories;

public sealed class JsonPrintTemplateRepository : IPrintTemplateRepository
{
    private const long CibPersonalVendorBankId = 52;
    private const string CibPersonalDragTemplatePrefix = "兴业个人拖拽版";
    private const string CibPersonalDragTemplateResourceName = "SpeedEmulator.Data.CibPersonalDragTemplates.json";

    private static readonly Lazy<IReadOnlyList<PrintTemplateDefinition>> CibPersonalDragTemplateDefinitions =
        new(LoadCibPersonalDragTemplateDefinitions, isThreadSafe: true);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object syncRoot = new();
    private readonly string storagePath;
    private Dictionary<long, List<PrintTemplate>> templatesByBank = [];
    private readonly Dictionary<string, List<PrintTemplate>> systemTemplateCache = [];
    private bool loaded;

    public JsonPrintTemplateRepository()
    {
        storagePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SpeedEmulator",
            "print-templates.json");
    }

    public Task<IReadOnlyList<PrintTemplate>> ListByBankAsync(Bank bank)
    {
        lock (syncRoot)
        {
            EnsureLoaded();
            var templates = GetCachedSystemTemplates(bank);
            if (templatesByBank.TryGetValue(bank.Id, out var savedTemplates))
            {
                if (RequiresVendorTemplateResync(bank, templates))
                {
                    var filteredTemplates = RemoveStaleVendorTemplateOverrides(savedTemplates, templates);
                    if (filteredTemplates.Count != savedTemplates.Count)
                    {
                        templatesByBank[bank.Id] = filteredTemplates;
                        savedTemplates = filteredTemplates;
                        Persist();
                    }
                }

                ApplySystemTemplateSettingsOverrides(templates, savedTemplates);

                var deletedTemplates = savedTemplates
                    .Where(item => item.IsDeleted && !IsSystemTemplateSettingsOverride(item))
                    .Select(item => item.Clone())
                    .ToList();
                templates.AddRange(savedTemplates
                    .Where(item => !item.IsDeleted && !IsSystemTemplateSettingsOverride(item))
                    .Select(item => item.Clone()));
                if (deletedTemplates.Count > 0)
                {
                    templates = templates
                        .Where(item => !deletedTemplates.Any(deleted => IsDeletedTemplateMatch(item, deleted)))
                        .ToList();
                }
            }

            templates = RemoveLocalSystemNameClones(templates);
            templates = DeduplicateDisplayTemplates(templates);
            return Task.FromResult<IReadOnlyList<PrintTemplate>>(templates);
        }
    }

    private static bool RequiresVendorTemplateResync(Bank bank, IReadOnlyCollection<PrintTemplate> systemTemplates)
    {
        return systemTemplates.Any(IsVendorBackedSystemTemplate);
    }

    private static List<PrintTemplate> RemoveStaleVendorTemplateOverrides(
        IEnumerable<PrintTemplate> savedTemplates,
        IReadOnlyCollection<PrintTemplate> systemTemplates)
    {
        var systemNameKeys = systemTemplates
            .Where(item => item.IsSystem && !item.IsDeleted)
            .Select(GetTemplateNameKey)
            .ToHashSet(StringComparer.Ordinal);
        var systemNameOnlyKeys = systemTemplates
            .Where(item => item.IsSystem && !item.IsDeleted)
            .Select(GetTemplateNameOnlyKey)
            .ToHashSet(StringComparer.Ordinal);
        var systemVendorKeys = systemTemplates
            .Where(item => IsVendorBackedSystemTemplate(item) && !item.IsDeleted)
            .Select(GetVendorTemplateKey)
            .ToHashSet(StringComparer.Ordinal);

        return savedTemplates
            .Where(item => IsSystemTemplateSettingsOverride(item)
                || !IsStaleVendorTemplateOverride(item, systemNameKeys, systemNameOnlyKeys, systemVendorKeys))
            .ToList();
    }

    private static bool IsSystemTemplateSettingsOverride(PrintTemplate template)
    {
        return template.IsPageRowsOverride || template.IsConfigOverride || template.DescendingOverride.HasValue;
    }

    private static void ApplySystemTemplateSettingsOverrides(
        IEnumerable<PrintTemplate> systemTemplates,
        IEnumerable<PrintTemplate> savedTemplates)
    {
        foreach (var settingsOverride in savedTemplates.Where(item =>
                     IsSystemTemplateSettingsOverride(item)
                     && !item.IsDeleted))
        {
            var systemTemplate = systemTemplates.FirstOrDefault(item =>
                item.IsSystem
                && IsSameSystemTemplatePageRowsIdentity(item, settingsOverride));
            if (systemTemplate is not null)
            {
                if (settingsOverride.IsConfigOverride)
                {
                    systemTemplate.Config = settingsOverride.Config.Clone();
                    systemTemplate.Config.RowCount = systemTemplate.PageRows;
                    systemTemplate.PageSize = settingsOverride.PageSize;
                    systemTemplate.IsConfigOverride = true;
                }

                if (settingsOverride.IsPageRowsOverride && settingsOverride.PageRows > 0)
                {
                    var pageRows = GetCalibratedSystemTemplatePageRows(systemTemplate, settingsOverride);
                    systemTemplate.PageRows = pageRows;
                    systemTemplate.Config.RowCount = pageRows;
                    systemTemplate.IsPageRowsOverride = true;
                }

                if (settingsOverride.DescendingOverride is { } descending)
                {
                    systemTemplate.Config.Descending = descending;
                    systemTemplate.DescendingOverride = descending;
                }
            }
        }
    }

    private static int GetCalibratedSystemTemplatePageRows(
        PrintTemplate systemTemplate,
        PrintTemplate pageRowsOverride)
    {
        // Previous releases stored 31 as the stock WeChat personal-template row count.
        // The vendor template's actual usable height fits 27 records; keep explicit user choices intact.
        return systemTemplate.BankId == 2
            && pageRowsOverride.PageRows == 31
            && string.Equals(systemTemplate.Name, "\u5fae\u4fe1\u4e2a\u4eba\u7248", StringComparison.Ordinal)
            ? 27
            : pageRowsOverride.PageRows;
    }

    private static bool IsStaleVendorTemplateOverride(
        PrintTemplate template,
        HashSet<string> systemNameKeys,
        HashSet<string> systemNameOnlyKeys,
        HashSet<string> systemVendorKeys)
    {
        if (template.IsSystem)
        {
            return false;
        }

        return systemNameKeys.Contains(GetTemplateNameKey(template))
            || systemNameOnlyKeys.Contains(GetTemplateNameOnlyKey(template))
            || (HasVendorIdentity(template) && systemVendorKeys.Contains(GetVendorTemplateKey(template)));
    }

    public Task SaveAsync(Bank bank, PrintTemplate template)
    {
        lock (syncRoot)
        {
            EnsureLoaded();
            if (!templatesByBank.TryGetValue(bank.Id, out var templates))
            {
                templates = [];
                templatesByBank[bank.Id] = templates;
            }

            if (template.IsSystem)
            {
                SaveSystemTemplateSettingsOverride(bank, template, templates);
                Persist();
                return Task.CompletedTask;
            }

            var copy = template.Clone();
            copy.BankId = bank.Id;
            copy.IsSystem = false;
            copy.IsDeleted = false;
            // A custom copy is a real template, not its source's settings marker.
            copy.IsPageRowsOverride = false;
            copy.IsConfigOverride = false;
            copy.DescendingOverride = null;
            templates.RemoveAll(item => item.IsDeleted && IsDeletedTemplateMatch(copy, item));

            var index = FindExistingTemplateIndex(templates, copy);
            if (index >= 0 && copy.Id <= 0)
            {
                copy.Id = templates[index].Id;
            }
            else if (index < 0 && copy.Id <= 0)
            {
                var maxId = templates
                    .Where(item => !item.IsDeleted && item.Id > 0)
                    .Select(item => item.Id)
                    .DefaultIfEmpty(0)
                    .Max();
                copy.Id = maxId + 1;
            }

            templates.RemoveAll(item =>
                !item.IsDeleted
                && item.Id != copy.Id
                && IsSameTemplateIdentity(item, copy));

            index = FindExistingTemplateIndex(templates, copy);
            if (index >= 0)
            {
                templates[index] = copy;
            }
            else
            {
                templates.Add(copy);
            }

            Persist();
            return Task.CompletedTask;
        }
    }

    public Task DeleteAsync(Bank bank, PrintTemplate template)
    {
        lock (syncRoot)
        {
            EnsureLoaded();
            if (!templatesByBank.TryGetValue(bank.Id, out var templates))
            {
                templates = [];
                templatesByBank[bank.Id] = templates;
            }

            if (template.IsSystem)
            {
                templates.RemoveAll(item =>
                    IsSystemTemplateSettingsOverride(item)
                    && IsSameSystemTemplatePageRowsIdentity(item, template));
            }

            var removedCount = templates.RemoveAll(item =>
                !item.IsSystem
                && !item.IsDeleted
                && item.Id == template.Id);
            if (removedCount == 0 && !template.IsSystem)
            {
                templates.RemoveAll(item => item.IsDeleted && IsDeletedTemplateMatch(template, item));
                var hidden = template.Clone();
                hidden.BankId = bank.Id;
                hidden.IsSystem = false;
                hidden.IsDeleted = true;
                hidden.PdfData = string.Empty;
                hidden.Config = new PrintPdfConfig();
                templates.Add(hidden);
            }

            Persist();
            return Task.CompletedTask;
        }
    }

    private static void SaveSystemTemplateSettingsOverride(
        Bank bank,
        PrintTemplate template,
        List<PrintTemplate> templates)
    {
        var copy = template.Clone();
        copy.Id = 0;
        copy.BankId = bank.Id;
        copy.IsSystem = false;
        copy.IsDeleted = false;
        copy.IsPageRowsOverride = template.IsPageRowsOverride || (!template.IsConfigOverride && !template.DescendingOverride.HasValue);
        copy.PdfData = string.Empty;
        copy.QuestPdfLayoutData = string.Empty;
        if (!copy.IsConfigOverride)
        {
            copy.Config = new PrintPdfConfig();
        }

        var index = templates.FindIndex(item =>
            !item.IsDeleted
            && IsSystemTemplateSettingsOverride(item)
            && IsSameSystemTemplatePageRowsIdentity(item, copy));
        if (index >= 0)
        {
            if (!copy.IsConfigOverride && templates[index].IsConfigOverride)
            {
                copy.IsConfigOverride = true;
                copy.Config = templates[index].Config.Clone();
                copy.PageSize = templates[index].PageSize;
            }
            copy.DescendingOverride ??= templates[index].DescendingOverride;
            if (!copy.IsPageRowsOverride && templates[index].IsPageRowsOverride)
            {
                copy.IsPageRowsOverride = true;
                copy.PageRows = templates[index].PageRows;
            }
            copy.Id = templates[index].Id;
            templates[index] = copy;
            return;
        }

        copy.Id = templates
            .Where(item => !item.IsDeleted && item.Id > 0)
            .Select(item => item.Id)
            .DefaultIfEmpty(0)
            .Max() + 1;
        templates.Add(copy);
    }

    private static bool IsSameSystemTemplatePageRowsIdentity(PrintTemplate left, PrintTemplate right)
    {
        return string.Equals(left.Name?.Trim(), right.Name?.Trim(), StringComparison.Ordinal)
            && left.VendorBankId == right.VendorBankId
            && left.VendorId == right.VendorId;
    }

    private static List<PrintTemplate> CreateSystemTemplates(Bank bank)
    {
        var definitions = ZhenchengTemplateCatalog.TryGetTemplateDefinitions(bank)?.ToList()
            ?? GetTemplateDefinitions(bank).ToList();
        definitions = ReplaceCibPersonalDragTemplates(bank, definitions);
        definitions = DeduplicateTemplateDefinitions(definitions).ToList();
        var templates = new List<PrintTemplate>(definitions.Count);
        for (var index = 0; index < definitions.Count; index++)
        {
            templates.Add(CreateSystemTemplate(bank, definitions[index], index));
        }

        return templates;
    }

    private static List<PrintTemplateDefinition> ReplaceCibPersonalDragTemplates(
        Bank bank,
        List<PrintTemplateDefinition> definitions)
    {
        if (!string.Equals(bank.Name, "兴业", StringComparison.Ordinal)
            || !string.Equals(bank.Type, BankTypes.Personal, StringComparison.Ordinal))
        {
            return definitions;
        }

        var dragTemplates = CibPersonalDragTemplateDefinitions.Value;
        if (dragTemplates.Count != 5)
        {
            return definitions;
        }

        return definitions
            .Where(item => !HasCibPersonalDragTemplateName(item.Name))
            .Concat(dragTemplates)
            .ToList();
    }

    private static IReadOnlyList<PrintTemplateDefinition> LoadCibPersonalDragTemplateDefinitions()
    {
        try
        {
            using var stream = typeof(JsonPrintTemplateRepository).Assembly
                .GetManifestResourceStream(CibPersonalDragTemplateResourceName);
            if (stream is null)
            {
                return [];
            }

            var templates = JsonSerializer.Deserialize<List<PrintTemplate>>(stream, JsonOptions) ?? [];
            var validTemplates = templates
                .Where(item => item.IsSystem
                    && item.VendorBankId == CibPersonalVendorBankId
                    && item.VendorId > 0
                    && HasCibPersonalDragTemplateName(item.Name)
                    && !string.IsNullOrWhiteSpace(item.PdfData))
                .ToList();
            if (validTemplates.Count != 5
                || validTemplates.Count(item => item.Name == "兴业个人拖拽版3") != 1
                || validTemplates.Count(item => item.Name == "兴业个人拖拽版2") != 2
                || validTemplates.Count(item => item.Name == "兴业个人拖拽版") != 2)
            {
                return [];
            }

            return validTemplates
                .Select(item => new PrintTemplateDefinition(
                    item.Name,
                    item.PageRows,
                    item.Remark,
                    item.PageSize,
                    item.Config?.Desc ?? string.Empty,
                    item.PdfData,
                    item.IsSystem,
                    item.VendorId,
                    item.VendorBankId,
                    item.Config))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private List<PrintTemplate> GetCachedSystemTemplates(Bank bank)
    {
        var cacheKey = GetSystemTemplateCacheKey(bank);
        if (!systemTemplateCache.TryGetValue(cacheKey, out var templates))
        {
            templates = CreateSystemTemplates(bank);
            systemTemplateCache[cacheKey] = templates.Select(item => item.Clone()).ToList();
        }

        return templates.Select(item => item.Clone()).ToList();
    }

    private static string GetSystemTemplateCacheKey(Bank bank)
    {
        var columns = bank.FlowColumns
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Name, StringComparer.Ordinal)
            .Select(item => string.Join(
                '\u001e',
                item.Order.ToString(CultureInfo.InvariantCulture),
                item.Name ?? string.Empty,
                item.Field ?? string.Empty,
                item.Type ?? string.Empty,
                item.Width.ToString(CultureInfo.InvariantCulture),
                item.Show ? "1" : "0"));

        return string.Join(
            '\u001f',
            bank.Id.ToString(CultureInfo.InvariantCulture),
            bank.Name,
            bank.Type,
            string.Join('\u001d', columns));
    }

    private static IEnumerable<PrintTemplateDefinition> DeduplicateTemplateDefinitions(IEnumerable<PrintTemplateDefinition> definitions)
    {
        return definitions
            .GroupBy(
                GetTemplateDefinitionDeduplicationKey,
                StringComparer.Ordinal)
            .Select(group => group
                .OrderByDescending(item => item.IsSystem)
                .ThenByDescending(item => item.VendorId > 0)
                .ThenByDescending(item => !string.IsNullOrWhiteSpace(item.PdfData))
                .First());
    }

    private static string GetTemplateDefinitionDeduplicationKey(PrintTemplateDefinition item)
    {
        var key = $"{NormalizeTemplateKeyPart(item.Name)}\u001f{NormalizeTemplateKeyPart(item.Remark)}\u001f{item.PageRows}\u001f{item.Orientation}";
        return IsCibPersonalDragTemplate(item.Name, item.VendorBankId) && item.VendorId > 0
            ? $"{key}\u001f{item.VendorBankId}\u001f{item.VendorId}"
            : key;
    }

    private static bool IsCibPersonalDragTemplate(string? name, long vendorBankId)
    {
        return vendorBankId == CibPersonalVendorBankId
            && HasCibPersonalDragTemplateName(name);
    }

    private static bool HasCibPersonalDragTemplateName(string? name)
    {
        return name?.StartsWith(CibPersonalDragTemplatePrefix, StringComparison.Ordinal) == true;
    }

    private static bool IsDeletedTemplateMatch(PrintTemplate template, PrintTemplate deleted)
    {
        if (template.IsSystem)
        {
            return false;
        }

        if (deleted.VendorId > 0 && template.VendorId == deleted.VendorId)
        {
            return true;
        }

        return template.Id == deleted.Id
            && string.Equals(NormalizeTemplateKeyPart(template.Name), NormalizeTemplateKeyPart(deleted.Name), StringComparison.Ordinal)
            && string.Equals(NormalizeTemplateKeyPart(template.Remark), NormalizeTemplateKeyPart(deleted.Remark), StringComparison.Ordinal)
            && template.PageRows == deleted.PageRows;
    }

    private static string NormalizeTemplateKeyPart(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return new string(value.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
    }

    private static List<PrintTemplate> DeduplicateDisplayTemplates(IEnumerable<PrintTemplate> templates)
    {
        return templates
            .GroupBy(GetTemplateIdentityKey, StringComparer.Ordinal)
            .Select(SelectDisplayTemplate)
            .ToList();
    }

    private static PrintTemplate SelectDisplayTemplate(IGrouping<string, PrintTemplate> group)
    {
        var items = group.ToList();
        var selected = items
            .OrderByDescending(IsVendorBackedSystemTemplate)
            .ThenByDescending(item => item.IsSystem)
            .ThenByDescending(item => item.Id > 0)
            .First();

        var systemTemplate = items.FirstOrDefault(item => item.IsSystem && !item.IsDeleted);
        if (systemTemplate is null || selected.IsSystem || !IsSystemConfigOverride(selected, systemTemplate))
        {
            return selected;
        }

        var display = selected.Clone();
        display.IsSystem = true;
        return display;
    }

    private static bool IsSystemConfigOverride(PrintTemplate localTemplate, PrintTemplate systemTemplate)
    {
        return localTemplate.Id > 0
            && !localTemplate.IsDeleted
            && localTemplate.VendorId <= 0
            && string.IsNullOrWhiteSpace(localTemplate.PdfData)
            && string.IsNullOrWhiteSpace(systemTemplate.PdfData)
            && string.Equals(GetTemplateNameKey(localTemplate), GetTemplateNameKey(systemTemplate), StringComparison.Ordinal);
    }

    private static List<PrintTemplate> RemoveLocalSystemNameClones(IEnumerable<PrintTemplate> templates)
    {
        var list = templates.ToList();
        var systemKeys = list
            .Where(item => item.IsSystem && !item.IsDeleted)
            .Select(GetTemplateNameKey)
            .ToHashSet(StringComparer.Ordinal);

        if (systemKeys.Count == 0)
        {
            return list;
        }

        return list
            .Where(item => !IsLocalSystemNameClone(item, systemKeys))
            .ToList();
    }

    private static bool IsLocalSystemNameClone(PrintTemplate template, HashSet<string> systemKeys)
    {
        return !template.IsSystem
            && !template.IsDeleted
            && template.VendorId <= 0
            && !string.IsNullOrWhiteSpace(template.PdfData)
            && !IsDerivedLocalTemplateNameStable(template.Name)
            && systemKeys.Contains(GetTemplateNameKey(template));
    }

    private static bool IsDerivedLocalTemplateNameSafe(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var derivedMarkers = new[]
        {
            "-复制",
            "_复制",
            " 复制",
            "-导入",
            "_导入",
            " 导入",
            "-改",
            "_改",
            " 改",
            "-copy",
            "_copy",
            " copy",
            "-import",
            "_import",
            " import"
        };

        return derivedMarkers.Any(marker => name.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsDerivedLocalTemplateNameStable(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var derivedMarkers = new[]
        {
            "-\u590d\u5236",
            "_\u590d\u5236",
            " \u590d\u5236",
            "-\u5bfc\u5165",
            "_\u5bfc\u5165",
            " \u5bfc\u5165",
            "-\u6539",
            "_\u6539",
            " \u6539",
            "-copy",
            "_copy",
            " copy",
            "-import",
            "_import",
            " import"
        };

        return derivedMarkers.Any(marker => name.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsDerivedLocalTemplateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return name.Contains("-复制", StringComparison.Ordinal)
            || name.Contains("_复制", StringComparison.Ordinal)
            || name.Contains(" 复制", StringComparison.Ordinal)
            || name.Contains("-导入", StringComparison.Ordinal)
            || name.Contains("_导入", StringComparison.Ordinal)
            || name.Contains(" 导入", StringComparison.Ordinal)
            || name.Contains("-改", StringComparison.Ordinal)
            || name.Contains("_改", StringComparison.Ordinal)
            || name.Contains(" 改", StringComparison.Ordinal);
    }

    private static string GetTemplateNameKey(PrintTemplate template)
    {
        return string.Join(
            '\u001f',
            NormalizeTemplateKeyPart(template.Name),
            NormalizeTemplateKeyPart(template.Remark),
            template.PageRows.ToString());
    }

    private static string GetTemplateNameOnlyKey(PrintTemplate template)
    {
        return NormalizeTemplateKeyPart(template.Name);
    }

    private static string GetVendorTemplateKey(PrintTemplate template)
    {
        return string.Join(
            '\u001f',
            template.VendorBankId.ToString(CultureInfo.InvariantCulture),
            template.VendorId.ToString(CultureInfo.InvariantCulture),
            NormalizeTemplateKeyPart(template.Name),
            NormalizeTemplateKeyPart(template.Remark),
            template.PageRows.ToString(CultureInfo.InvariantCulture));
    }

    private static bool IsVendorBackedSystemTemplate(PrintTemplate template)
    {
        return template.IsSystem && HasVendorIdentity(template);
    }

    private static bool HasVendorIdentity(PrintTemplate template)
    {
        return template.VendorId > 0 || template.VendorBankId > 0;
    }

    private static int FindExistingTemplateIndex(List<PrintTemplate> templates, PrintTemplate template)
    {
        if (template.Id > 0)
        {
            var byId = templates.FindIndex(item => !item.IsDeleted && item.Id == template.Id);
            if (byId >= 0)
            {
                return byId;
            }
        }

        return templates.FindIndex(item => !item.IsDeleted && IsSameTemplateIdentity(item, template));
    }

    private static bool IsSameTemplateIdentity(PrintTemplate left, PrintTemplate right)
    {
        return string.Equals(GetTemplateIdentityKey(left), GetTemplateIdentityKey(right), StringComparison.Ordinal);
    }

    private static string GetTemplateIdentityKey(PrintTemplate template)
    {
        var vendorKey = HasVendorIdentity(template)
            ? $"vendor:{template.VendorBankId}:{template.VendorId}"
            : "local";

        return string.Join(
            '\u001f',
            vendorKey,
            NormalizeTemplateKeyPart(template.Name),
            NormalizeTemplateKeyPart(template.Remark),
            template.PageRows.ToString());
    }

    private static PrintTemplate CreateSystemTemplate(Bank bank, PrintTemplateDefinition definition, int index)
    {
        var columns = CreateStatementColumns(bank).ToList();
        var pageRows = GetDisplayRowCount(bank, definition);

        if (columns.Count == 0)
        {
            columns.Add(new PrintPdfColumn
            {
                Name = "交易日期",
                Field = nameof(FlowRecord.AccountTime),
                Type = "DateTime",
                Width = 74
            });
        }

        var config = definition.Config?.Clone();
        if (config is null)
        {
            config = new PrintPdfConfig
            {
                Name = definition.Name,
                Desc = definition.Description,
                RowCount = pageRows <= 0 ? 28 : pageRows,
                MarginLeft = definition.Orientation == "A4Portrait" ? 54 : 22,
                MarginTop = definition.Orientation == "A4Portrait" ? 54 : 22,
                MarginRight = definition.Orientation == "A4Portrait" ? 54 : 22,
                MarginBottom = definition.Orientation == "A4Portrait" ? 40 : 22,
                HeaderFontSize = definition.Orientation == "A4Portrait" ? 7 : 8,
                BodyFontSize = definition.Orientation == "A4Portrait" ? 5.2 : 6.2,
                ColumnMinHeight = definition.Orientation == "A4Portrait" ? 13 : 15,
                SealWidth = definition.Orientation == "A4Portrait" ? 86 : 104,
                Columns = columns
            };
        }
        else
        {
            config.Name = string.IsNullOrWhiteSpace(config.Name) ? definition.Name : config.Name;
            if (pageRows > 0)
            {
                config.RowCount = pageRows;
            }

            if (config.RowCount <= 0)
            {
                config.RowCount = pageRows <= 0 ? 28 : pageRows;
            }

            if (config.Columns.Count == 0)
            {
                config.Columns = columns;
            }
        }

        if (bank.Type == BankTypes.Personal
            && (string.Equals(bank.Name, "农行", StringComparison.Ordinal)
                || (string.Equals(bank.Name, "光大", StringComparison.Ordinal)
                    && string.Equals(definition.Name, "光大个人电子版", StringComparison.Ordinal))))
        {
            config.Descending = true;
        }

        return new PrintTemplate
        {
            Id = -(index + 1),
            BankId = bank.Id,
            VendorId = definition.VendorId,
            VendorBankId = definition.VendorBankId,
            IsSystem = definition.IsSystem,
            Name = definition.Name,
            PageSize = definition.Orientation,
            PageRows = pageRows,
            Remark = definition.Remark,
            PdfData = definition.PdfData,
            Config = config
        };
    }

    private static int GetDisplayRowCount(Bank bank, PrintTemplateDefinition definition)
    {
        if (bank.Id == 2
            && bank.Type == BankTypes.Personal
            && string.Equals(definition.Name, "\u5fae\u4fe1\u4e2a\u4eba\u7248", StringComparison.Ordinal))
        {
            return 27;
        }

        return bank.Id == 11
            && bank.Type == BankTypes.Personal
            && string.Equals(definition.Name, "\u519C\u884C\u4E2A\u4EBA\u7EB8\u8D28\u7248", StringComparison.Ordinal)
            ? 46
            : definition.PageRows;
    }

    private static IEnumerable<PrintTemplateDefinition> GetTemplateDefinitions(Bank bank)
    {
        var name = bank.Name;
        var typeName = bank.GetBankType();

        if (name == "农行" && bank.Type == BankTypes.Personal)
        {
            yield return Template("农行个人电子版（最新版）", 0, string.Empty, "A4Portrait");
            yield return Template("农行个人电子版2", 0, string.Empty, "A4Portrait");
            yield return Template("农行个人电子版", 46, string.Empty, "A4Portrait");
            for (var version = 10; version >= 2; version--)
            {
                yield return Template($"农行个人纸质版{version}", version is 10 ? 0 : version is 9 ? 27 : version is 4 or 3 ? 30 : 15, VersionRemark(version), "A4Portrait");
            }

            yield return Template("农行个人纸质版", 15, string.Empty, "A4Portrait");
            yield return Template("农行个人苏州版", 0, "2025(苏州)", "A4Portrait");
            yield return Template("农行个人长沙版", 0, string.Empty, "A4Portrait");
            yield break;
        }

        if (bank.Type == BankTypes.Corporate)
        {
            yield return Template($"{name}电子版", 0, string.Empty, "A4Portrait");
            yield return Template($"{name}电子版2", 0, string.Empty, "A4Portrait");
            yield return Template($"{name}纸质版", 15, string.Empty, "A4Portrait");
            yield return Template($"{name}纸质版2", 15, string.Empty, "A4Portrait");
            yield break;
        }

        foreach (var item in GetPersonalTemplateNames(name))
        {
            yield return item;
        }

        static string VersionRemark(int version)
        {
            return version switch
            {
                10 => "2025(苏州)",
                9 => "2025",
                8 => "2025(6)",
                7 => "2025(5)",
                _ => string.Empty
            };
        }

        PrintTemplateDefinition Template(string templateName, int rows, string remark, string orientation)
        {
            return new PrintTemplateDefinition(
                templateName,
                rows,
                remark,
                orientation,
                $"{bank.Name}{typeName}系统打印模板");
        }

        IEnumerable<PrintTemplateDefinition> GetPersonalTemplateNames(string bankName)
        {
            var rows = bankName switch
            {
                "支付宝" or "微信" => 30,
                "中行" or "中信" or "工行" or "建行" => 27,
                _ => 15
            };

            if (bankName == "民生")
            {
                yield return Template("民生个人电子版", 0, string.Empty, "A4Portrait");
                yield return Template("民生个人电子版2", 0, string.Empty, "A4Portrait");
                yield return Template("民生个人纸质版", rows, string.Empty, "A4Portrait");
                yield return Template("民生个人纸质版2", rows, string.Empty, "A4Portrait");
                yield break;
            }

            if (bankName == "平安")
            {
                yield return Template("平安个人电子版", 0, string.Empty, "A4Portrait");
                yield return Template("平安个人电子版2", 0, string.Empty, "A4Portrait");
                yield return Template("平安个人电子版3", 0, string.Empty, "A4Portrait");
                yield return Template("平安个人电子版4", 0, "邮件同步", "A4Portrait");
                yield return Template("平安个人纸质版1", rows, string.Empty, "A4Portrait");
                yield return Template("平安个人纸质版2", rows, string.Empty, "A4Portrait");
                yield break;
            }

            if (bankName == "交行")
            {
                yield return Template("交行个人电子版", 0, string.Empty, "A4Portrait");
                yield return Template("交行个人电子版3", 0, string.Empty, "A4Portrait");
                yield return Template("交行个人纸质版", rows, string.Empty, "A4Portrait");
                yield break;
            }

            if (bankName == "工行")
            {
                yield return Template("工行个人电子版", 0, string.Empty, "A4Portrait");
                yield return Template("工行个人电子版2", 0, string.Empty, "A4Portrait");
                yield return Template("工行个人纸质版", rows, string.Empty, "A4Portrait");
                yield return Template("工行个人纸质版2", rows, string.Empty, "A4Portrait");
                yield break;
            }

            yield return Template($"{bankName}个人电子版", 0, string.Empty, "A4Portrait");
            yield return Template($"{bankName}个人纸质版", rows, string.Empty, "A4Portrait");
            yield return Template($"{bankName}个人纸质版2", rows, string.Empty, "A4Portrait");
        }
    }

    private static PrintPdfColumn CreatePrintColumn(ColumnDefinition column)
    {
        var width = column.Width <= 0 ? 100 : column.Width;
        if (IsIdColumn(column))
        {
            width = Math.Clamp(width, 36, 52);
        }

        return new PrintPdfColumn
        {
            Name = column.Name ?? string.Empty,
            Field = column.Field ?? string.Empty,
            Type = column.Type ?? string.Empty,
            Width = Math.Clamp(width, 36, 180),
            LineHeight = 18,
            FontSize = 8
        };
    }

    private static IEnumerable<PrintPdfColumn> CreateStatementColumns(Bank bank)
    {
        var visibleColumns = bank.FlowColumns
            .Select((column, index) => new { Column = column, Index = index })
            .Where(item => item.Column.Show
                && !string.IsNullOrWhiteSpace(item.Column.Field)
                && !IsIdColumn(item.Column))
            .OrderBy(item => item.Column.Order)
            .ThenBy(item => item.Index)
            .ToList();

        var addedDateTime = false;
        foreach (var item in visibleColumns)
        {
            var column = item.Column;
            if (string.Equals(column.Field, nameof(FlowRecord.AccountTime), StringComparison.OrdinalIgnoreCase))
            {
                if (!addedDateTime)
                {
                    addedDateTime = true;
                    yield return new PrintPdfColumn
                    {
                        Name = "交易日期",
                        Field = nameof(FlowRecord.AccountTime),
                        Type = "Date",
                        Width = 52,
                        LineHeight = 13,
                        FontSize = 5.2
                    };
                    yield return new PrintPdfColumn
                    {
                        Name = "交易时间",
                        Field = nameof(FlowRecord.AccountTime),
                        Type = "Time",
                        Width = 50,
                        LineHeight = 13,
                        FontSize = 5.2
                    };
                }

                continue;
            }

            var printColumn = CreatePrintColumn(column);
            printColumn.Width = GetStatementColumnWidth(column, printColumn.Width);
            yield return printColumn;
        }
    }

    private static double GetStatementColumnWidth(ColumnDefinition column, double fallback)
    {
        return column.Field switch
        {
            nameof(FlowRecord.TradeMoney) => 58,
            nameof(FlowRecord.Balance) or nameof(FlowRecord.BalanceAmount) => 62,
            nameof(FlowRecord.LogNum) => 68,
            nameof(FlowRecord.TradeChannel) => 52,
            nameof(FlowRecord.Remark) => 130,
            nameof(FlowRecord.OppositeUsername) => 88,
            nameof(FlowRecord.OppositeAccount) => 88,
            nameof(FlowRecord.OppositeBank) => 88,
            _ => Math.Clamp(fallback, 44, 120)
        };
    }

    private static bool IsIdColumn(ColumnDefinition column)
    {
        return string.Equals(column.Name, "ID", StringComparison.OrdinalIgnoreCase)
            || string.Equals(column.Field, nameof(FlowRecord.Index), StringComparison.OrdinalIgnoreCase);
    }

    private sealed record PrintTemplateDefinition(
        string Name,
        int PageRows,
        string Remark,
        string Orientation,
        string Description,
        string PdfData = "",
        bool IsSystem = true,
        long VendorId = 0,
        long VendorBankId = 0,
        PrintPdfConfig? Config = null);

    private sealed class ZhenchengTemplateCatalog
    {
        private const string CoreDllName = "caiwu-core.dll";

        private static readonly string[] PdfTemplateTypeNames =
        [
            "MainEntry.entity.PDFTemplate",
            "caiwu_core.entity.PDFTemplate"
        ];

        private static readonly string[] PdfConfigTypeNames =
        [
            "MainEntry.entity.PdfConfig.PDFConfig",
            "caiwu_core.entity.PdfConfig.PDFConfig"
        ];

        private static readonly object CatalogSyncRoot = new();
        private static ZhenchengTemplateCatalog? current;
        private static bool attemptedLoad;

        private readonly Dictionary<long, List<VendorTemplateItem>> templatesByVendorBankId;
        private readonly IReadOnlyList<VendorTemplateItem> builtInTemplates;

        private ZhenchengTemplateCatalog(
            Dictionary<long, List<VendorTemplateItem>> templatesByVendorBankId,
            IReadOnlyList<VendorTemplateItem> builtInTemplates)
        {
            this.templatesByVendorBankId = templatesByVendorBankId;
            this.builtInTemplates = builtInTemplates;
        }

        public static IReadOnlyList<PrintTemplateDefinition>? TryGetTemplateDefinitions(Bank bank)
        {
            var catalog = GetCatalog();
            if (catalog is null)
            {
                return null;
            }

            var items = catalog.ResolveTemplates(bank);
            if (items.Count == 0)
            {
                return null;
            }

            return items
                .Select(item => new PrintTemplateDefinition(
                    item.Name,
                    item.PageRows,
                    item.Remark,
                    "A4Portrait",
                    $"{bank.Name}{bank.GetBankType()}系统打印模板",
                    item.PdfData,
                    item.IsSystem,
                    item.Id,
                    item.BankId,
                    item.Config))
                .ToList();
        }

        private static ZhenchengTemplateCatalog? GetCatalog()
        {
            lock (CatalogSyncRoot)
            {
                if (attemptedLoad)
                {
                    return current;
                }

                attemptedLoad = true;
                try
                {
                    current = LoadCatalog();
                }
                catch
                {
                    current = null;
                }

                return current;
            }
        }

        private static ZhenchengTemplateCatalog? LoadCatalog()
        {
            var vendorDir = ResolveVendorDir();
            if (vendorDir is null)
            {
                return null;
            }

            var mainDll = Path.Combine(vendorDir, ZhenchengRuntimeLocator.MainDllName);
            var previousDirectory = Directory.GetCurrentDirectory();
            Directory.SetCurrentDirectory(vendorDir);
            try
            {
                Environment.SetEnvironmentVariable(
                    "PATH",
                    vendorDir + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? string.Empty));

                var loadContext = new VendorLoadContext(mainDll);
                var assemblies = LoadVendorAssemblies(loadContext, mainDll, vendorDir).ToList();
                var pdfTemplateType = FindType(assemblies, PdfTemplateTypeNames)
                    ?? assemblies
                        .SelectMany(GetLoadableTypes)
                        .FirstOrDefault(type => string.Equals(type.Name, "PDFTemplate", StringComparison.Ordinal));
                if (pdfTemplateType is null)
                {
                    return null;
                }

                var pdfConfigType = FindType(assemblies, PdfConfigTypeNames)
                    ?? assemblies
                        .SelectMany(GetLoadableTypes)
                        .FirstOrDefault(type =>
                            string.Equals(type.Name, "PDFConfig", StringComparison.Ordinal)
                            && (type.Namespace?.Contains("PdfConfig", StringComparison.Ordinal) ?? false));
                var listMethod = FindTemplateListMethod(assemblies, pdfTemplateType);

                if (listMethod is null)
                {
                    return null;
                }

                var configFactory = pdfConfigType is null ? null : TryGetConfigFactory(assemblies, pdfConfigType);
                var result = new Dictionary<long, List<VendorTemplateItem>>();
                var parameterType = listMethod.GetParameters()[0].ParameterType;
                for (var bankId = 1L; bankId <= 180L; bankId++)
                {
                    try
                    {
                        var argument = Convert.ChangeType(bankId, parameterType);
                        var value = InvokeSilently(() => listMethod.Invoke(null, [argument]));
                        if (value is not IEnumerable enumerable)
                        {
                            continue;
                        }

                        var items = enumerable
                            .Cast<object>()
                            .Select(item => ReadTemplate(item, bankId, configFactory))
                            .Where(item => !string.IsNullOrWhiteSpace(item.Name))
                            .ToList();
                        if (items.Count > 0)
                        {
                            result[bankId] = items;
                        }
                    }
                    catch
                    {
                        // Some vendor bank ids can fail if local template data is incomplete.
                        // Keep scanning so one bad id does not disable all printing templates.
                    }
                }

                var builtInTemplates = ReadBuiltInTemplates(configFactory, pdfConfigType);
                return result.Count == 0 && builtInTemplates.Count == 0
                    ? null
                    : new ZhenchengTemplateCatalog(result, builtInTemplates);
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        private static IEnumerable<Assembly> LoadVendorAssemblies(
            VendorLoadContext loadContext,
            string mainDll,
            string vendorDir)
        {
            var loaded = new List<Assembly>();
            AddVendorAssembly(loaded, loadContext, mainDll);
            AddVendorAssembly(loaded, loadContext, Path.Combine(vendorDir, CoreDllName));
            return loaded;
        }

        private static void AddVendorAssembly(
            ICollection<Assembly> assemblies,
            VendorLoadContext loadContext,
            string assemblyPath)
        {
            if (!File.Exists(assemblyPath)
                || assemblies.Any(item => string.Equals(item.Location, assemblyPath, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            try
            {
                assemblies.Add(loadContext.LoadFromAssemblyPath(assemblyPath));
            }
            catch
            {
                // Older vendor runtimes did not split the core assembly. Keep the main assembly path usable.
            }
        }

        private static Type? FindType(IEnumerable<Assembly> assemblies, IEnumerable<string> typeNames)
        {
            foreach (var typeName in typeNames)
            {
                foreach (var assembly in assemblies)
                {
                    var type = assembly.GetType(typeName, throwOnError: false);
                    if (type is not null)
                    {
                        return type;
                    }
                }
            }

            return null;
        }

        private static MethodInfo? FindTemplateListMethod(IEnumerable<Assembly> assemblies, Type pdfTemplateType)
        {
            foreach (var assembly in assemblies)
            {
                foreach (var type in GetLoadableTypes(assembly))
                {
                    MethodInfo[] methods;
                    try
                    {
                        methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (var method in methods)
                    {
                        try
                        {
                            var parameters = method.GetParameters();
                            if (parameters.Length == 1
                                && (parameters[0].ParameterType == typeof(long) || parameters[0].ParameterType == typeof(int))
                                && IsTemplateListReturnType(method.ReturnType, pdfTemplateType))
                            {
                                return method;
                            }
                        }
                        catch
                        {
                            // Some vendor metadata can reference optional assemblies; skip only that method.
                        }
                    }
                }
            }

            return null;
        }

        private static bool IsTemplateListReturnType(Type returnType, Type pdfTemplateType)
        {
            return returnType.IsGenericType
                && returnType.GetGenericTypeDefinition() == typeof(List<>)
                && returnType.GetGenericArguments()[0] == pdfTemplateType;
        }

        private IReadOnlyList<VendorTemplateItem> ResolveTemplates(Bank bank)
        {
            var best = templatesByVendorBankId
                .Select(item => new { item.Key, item.Value, Score = ScoreTemplates(bank, item.Value) })
                .Where(item => item.Score > 0)
                .OrderByDescending(item => item.Score)
                .ThenBy(item => item.Key)
                .FirstOrDefault();

            var resolved = new List<VendorTemplateItem>();
            if (best is not null)
            {
                resolved.AddRange(best.Value);
            }

            resolved.AddRange(builtInTemplates
                .Where(item => ScoreTemplateName(bank, item.Name) > 0));

            return resolved
                .GroupBy(item => item.Name, StringComparer.Ordinal)
                .Select(group => group
                    .OrderByDescending(item => item.BankId > 0)
                    .ThenByDescending(item => item.Id > 0)
                    .ThenByDescending(item => !string.IsNullOrWhiteSpace(item.PdfData))
                    .First())
                .OrderBy(item => item.Name, StringComparer.Ordinal)
                .ToList();
        }

        private static IReadOnlyList<VendorTemplateItem> ReadBuiltInTemplates(
            MethodInfo? configFactory,
            Type? pdfConfigType)
        {
            if (configFactory?.DeclaringType is null || pdfConfigType is null)
            {
                return [];
            }

            var result = new List<VendorTemplateItem>();
            foreach (var method in configFactory.DeclaringType
                         .GetMethods(BindingFlags.Public | BindingFlags.Static)
                         .Where(method => method.ReturnType == pdfConfigType && method.GetParameters().Length == 0))
            {
                var config = InvokeSilently(() => method.Invoke(null, null));
                if (config is null)
                {
                    continue;
                }

                var pageRows = ConvertToInt(GetPropertyValue(config, "RowCount"));
                result.Add(new VendorTemplateItem(
                    0,
                    0,
                    method.Name,
                    pageRows,
                    string.Empty,
                    string.Empty,
                    true,
                    ReadPdfConfig(config, method.Name, pageRows)));
            }

            return result
                .GroupBy(item => item.Name, StringComparer.Ordinal)
                .Select(group => group.First())
                .ToList();
        }

        private static int ScoreTemplates(Bank bank, IReadOnlyList<VendorTemplateItem> templates)
        {
            return templates.Sum(item => ScoreTemplateName(bank, item.Name));
        }

        private static int ScoreTemplateName(Bank bank, string templateName)
        {
            var bankName = bank.Name;
            var isCorporate = bank.Type == BankTypes.Corporate;
            if (!isCorporate && templateName.Contains("对公", StringComparison.Ordinal))
            {
                return 0;
            }

            if (isCorporate && templateName.Contains("个人", StringComparison.Ordinal))
            {
                return 0;
            }

            var aliases = GetBankTemplateAliases(bankName).ToList();
            var score = 0;

            if (isCorporate)
            {
                if (templateName.Contains(bankName, StringComparison.Ordinal))
                {
                    score += 100;
                }

                foreach (var alias in aliases)
                {
                    if (templateName.Contains($"{alias}对公", StringComparison.Ordinal)
                        || templateName.Contains($"对公{alias}", StringComparison.Ordinal))
                    {
                        score += 120;
                    }
                    else if (templateName.Contains(alias, StringComparison.Ordinal))
                    {
                        score += 30;
                    }
                }

            }
            else
            {
                if (templateName.Contains(bankName, StringComparison.Ordinal))
                {
                    score += 100;
                }

                foreach (var alias in aliases)
                {
                    if (templateName.Contains($"{alias}个人", StringComparison.Ordinal)
                        || templateName.Contains($"个人{alias}", StringComparison.Ordinal))
                    {
                        score += 120;
                    }
                    else if (templateName.Contains(alias, StringComparison.Ordinal))
                    {
                        score += 30;
                    }
                }

            }

            return Math.Max(0, score);
        }

        private static IEnumerable<string> GetBankTemplateAliases(string bankName)
        {
            var baseName = bankName
                .Replace("个人", string.Empty, StringComparison.Ordinal)
                .Replace("对公", string.Empty, StringComparison.Ordinal);

            if (!string.IsNullOrWhiteSpace(bankName))
            {
                yield return bankName;
            }

            if (!string.IsNullOrWhiteSpace(baseName) && baseName != bankName)
            {
                yield return baseName;
            }

            string[] extraAliases = baseName switch
            {
                "工行" => ["工商"],
                "农行" => ["农业"],
                "建行" => ["建设"],
                "中行" => ["中国银行"],
                "交行" => ["交通"],
                "招行" => ["招商"],
                "个人农商" or "对公农商" or "农商" => ["农商"],
                _ => Array.Empty<string>()
            };

            foreach (var alias in extraAliases)
            {
                yield return alias;
            }
        }

        private static MethodInfo? TryGetConfigFactory(IEnumerable<Assembly> assemblies, Type pdfConfigType)
        {
            foreach (var assembly in assemblies)
            {
                foreach (var type in GetLoadableTypes(assembly))
                {
                    MethodInfo[] methods;
                    try
                    {
                        methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (var method in methods)
                    {
                        try
                        {
                            var parameters = method.GetParameters();
                            if (method.ReturnType == pdfConfigType
                                && parameters.Length == 1
                                && parameters[0].ParameterType == typeof(string))
                            {
                                return method;
                            }
                        }
                        catch
                        {
                            // Some vendor metadata can reference optional assemblies; skip only that method.
                        }
                    }
                }
            }

            return null;
        }

        private static VendorTemplateItem ReadTemplate(object source, long bankId, MethodInfo? configFactory)
        {
            var type = source.GetType();
            var name = Convert.ToString(type.GetProperty("Name")?.GetValue(source)) ?? string.Empty;
            var recordPageSize = ConvertToInt(type.GetProperty("PageSize")?.GetValue(source));
            var pdfData = Convert.ToString(type.GetProperty("PdfData")?.GetValue(source)) ?? string.Empty;
            var vendorConfig = type.GetProperty("PdfConfig")?.GetValue(source);
            if (vendorConfig is null && configFactory is not null && !string.IsNullOrWhiteSpace(name))
            {
                vendorConfig = InvokeSilently(() => configFactory.Invoke(null, [name]));
            }

            var config = ReadPdfConfig(vendorConfig, name, recordPageSize);
            if (TryReadAccountTimeSortDirection(pdfData, out var descending))
            {
                config ??= new PrintPdfConfig { Name = name };
                config.Descending = descending;
            }
            var pageRows = config?.RowCount > 0 ? config.RowCount : recordPageSize;

            return new VendorTemplateItem(
                ConvertToLong(type.GetProperty("Id")?.GetValue(source)),
                bankId,
                name,
                pageRows,
                Convert.ToString(type.GetProperty("Remark")?.GetValue(source)) ?? string.Empty,
                pdfData,
                ConvertToBool(type.GetProperty("IsSystem")?.GetValue(source), defaultValue: true),
                config);
        }

        private static bool TryReadAccountTimeSortDirection(string pdfData, out bool descending)
        {
            descending = false;
            if (string.IsNullOrWhiteSpace(pdfData))
            {
                return false;
            }

            var match = Regex.Match(
                pdfData,
                @"<Sort\s+isList=""true""\s+count=""2"">\s*<value>(?<direction>ASC|DESC)</value>\s*<value>AccountTime</value>\s*</Sort>",
                RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                return false;
            }

            descending = string.Equals(match.Groups["direction"].Value, "DESC", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        private static PrintPdfConfig? ReadPdfConfig(object? source, string templateName, int pageRows)
        {
            if (source is null)
            {
                return null;
            }

            var config = new PrintPdfConfig
            {
                Name = templateName,
                Desc = Convert.ToString(GetPropertyValue(source, "Name")) ?? string.Empty,
                RowCount = ConvertToInt(GetPropertyValue(source, "RowCount")),
                TableHeight = ConvertToDouble(GetPropertyValue(source, "TableHight")),
                MarginLeft = ConvertToDouble(GetPropertyValue(source, "MarginLeft")),
                MarginTop = ConvertToDouble(GetPropertyValue(source, "MarginTop")),
                MarginRight = ConvertToDouble(GetPropertyValue(source, "MarginRight")),
                MarginBottom = ConvertToDouble(GetPropertyValue(source, "MarginBottom")),
                FontFamily = Convert.ToString(GetPropertyValue(source, "FontFamily")) ?? string.Empty,
                TabSize = ConvertToDouble(GetPropertyValue(source, "TabSize")),
                ColumnMinHeight = ConvertToDouble(GetPropertyValue(source, "ColumnMinHeight")),
                Descending = ConvertToBool(GetPropertyValue(source, "Desc"), defaultValue: false),
                SealLeft = ConvertToDouble(GetPropertyValue(source, "ZhangLeft")),
                SealTop = ConvertToDouble(GetPropertyValue(source, "ZhangTop")),
                SealRight = ConvertToDouble(GetPropertyValue(source, "ZhangRight")),
                SealBottom = ConvertToDouble(GetPropertyValue(source, "ZhangBottom")),
                SealWidth = ConvertToDouble(GetPropertyValue(source, "ZhangSize")),
                Columns = ReadPdfColumns(GetPropertyValue(source, "PdfColumns")).ToList()
            };

            if (config.RowCount <= 0)
            {
                config.RowCount = pageRows > 0 ? pageRows : 28;
            }

            if (config.ColumnMinHeight <= 0)
            {
                config.ColumnMinHeight = 13;
            }

            if (string.IsNullOrWhiteSpace(config.FontFamily))
            {
                config.FontFamily = "Microsoft YaHei";
            }

            var firstColumn = config.Columns.FirstOrDefault();
            if (firstColumn is not null)
            {
                config.HeaderFontSize = firstColumn.FontSize;
                config.BodyFontSize = firstColumn.FontSize;
            }

            return config;
        }

        private static IEnumerable<PrintPdfColumn> ReadPdfColumns(object? source)
        {
            if (source is not IEnumerable columns)
            {
                yield break;
            }

            foreach (var item in columns.Cast<object>())
            {
                var name = Convert.ToString(GetPropertyValue(item, "Name")) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var (field, resolvedType) = ExcelColumnFieldResolver.ResolveFlowRecordField(name);
                yield return new PrintPdfColumn
                {
                    Name = name,
                    Field = field ?? $"[{name}]",
                    Type = ResolvePdfColumnType(name, resolvedType),
                    Width = ConvertToDouble(GetPropertyValue(item, "ColumnWidth"), 100),
                    FontSize = ConvertToDouble(GetPropertyValue(item, "FontSize"), 8),
                    FontFamily = Convert.ToString(GetPropertyValue(item, "FontFamily")) ?? string.Empty,
                    LineHeight = ConvertToDouble(GetPropertyValue(item, "LineHeight"), 1)
                };
            }
        }

        private static string ResolvePdfColumnType(string name, string resolvedType)
        {
            if (name.Contains("交易日期", StringComparison.Ordinal)
                || (name.Contains("日期", StringComparison.Ordinal) && !name.Contains("时间", StringComparison.Ordinal)))
            {
                return "Date";
            }

            if (name.Contains("交易时间", StringComparison.Ordinal)
                || (name.Contains("时间", StringComparison.Ordinal) && !name.Contains("日期", StringComparison.Ordinal)))
            {
                return "Time";
            }

            return resolvedType;
        }

        private static object? GetPropertyValue(object source, string propertyName)
        {
            try
            {
                return source.GetType().GetProperty(propertyName)?.GetValue(source);
            }
            catch
            {
                return null;
            }
        }

        private static long ConvertToLong(object? value)
        {
            return value switch
            {
                long number => number,
                int number => number,
                short number => number,
                byte number => number,
                string text when long.TryParse(text, out var parsed) => parsed,
                _ => 0
            };
        }

        private static int ConvertToInt(object? value)
        {
            return value switch
            {
                int number => number,
                long number => (int)number,
                short number => number,
                byte number => number,
                string text when int.TryParse(text, out var parsed) => parsed,
                _ => 0
            };
        }

        private static double ConvertToDouble(object? value, double defaultValue = 0)
        {
            return value switch
            {
                double number => number,
                float number => number,
                decimal number => (double)number,
                int number => number,
                long number => number,
                short number => number,
                byte number => number,
                string text when double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) => parsed,
                string text when double.TryParse(text, NumberStyles.Any, CultureInfo.CurrentCulture, out var parsed) => parsed,
                _ => defaultValue
            };
        }

        private static bool ConvertToBool(object? value, bool defaultValue)
        {
            return value switch
            {
                bool boolean => boolean,
                string text when bool.TryParse(text, out var parsed) => parsed,
                string text when text == "1" || text == "是" => true,
                string text when text == "0" || text == "否" => false,
                _ => defaultValue
            };
        }

        private static T? InvokeSilently<T>(Func<T?> action)
        {
            var output = Console.Out;
            var error = Console.Error;
            try
            {
                Console.SetOut(TextWriter.Null);
                Console.SetError(TextWriter.Null);
                return action();
            }
            finally
            {
                Console.SetOut(output);
                Console.SetError(error);
            }
        }

        private static string? ResolveVendorDir()
        {
            return ZhenchengRuntimeLocator.Resolve();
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

        private sealed record VendorTemplateItem(long Id, long BankId, string Name, int PageRows, string Remark, string PdfData, bool IsSystem, PrintPdfConfig? Config);

        private sealed class VendorLoadContext : AssemblyLoadContext
        {
            private readonly AssemblyDependencyResolver resolver;

            public VendorLoadContext(string mainAssemblyPath)
                : base(isCollectible: false)
            {
                resolver = new AssemblyDependencyResolver(mainAssemblyPath);
            }

            protected override Assembly? Load(AssemblyName assemblyName)
            {
                var path = resolver.ResolveAssemblyToPath(assemblyName);
                return path is null ? null : LoadFromAssemblyPath(path);
            }

            protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
            {
                var path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
                return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
            }
        }
    }

    private void EnsureLoaded()
    {
        if (loaded)
        {
            return;
        }

        var directory = Path.GetDirectoryName(storagePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(storagePath))
        {
            try
            {
                var json = File.ReadAllText(storagePath);
                templatesByBank = JsonSerializer.Deserialize<Dictionary<long, List<PrintTemplate>>>(json, JsonOptions) ?? [];
            }
            catch (JsonException)
            {
                templatesByBank = [];
            }
        }

        loaded = true;
    }

    private void Persist()
    {
        var directory = Path.GetDirectoryName(storagePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(storagePath, JsonSerializer.Serialize(templatesByBank, JsonOptions));
    }
}
