using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestIcbcCorporateExcel(List<Entry> catalog)
    {
        var exportColumns = typeof(TableExcelService).GetMethod("GetFlowExportColumns", Static)!;
        File.WriteAllText(Path.Combine(Output, "icbc-corporate-excel-bindings.json"), JsonSerializer.Serialize(
            catalog.GroupBy(entry => entry.Bank.Name).Select(group => group.First().Bank).Select(bank => new
            {
                bank.Name, bank.Type,
                Columns = ((IEnumerable<ColumnDefinition>)exportColumns.Invoke(null, [bank])!).Select(column => new { column.Name, column.Field, column.Type })
            }), Json));

        var entry = catalog.First(item => item.Bank.Name == "工行对公");
        var service = new TableExcelService();
        foreach (var binding in new[] { "default", "custom", "canonical" })
        {
            var bank = binding == "default" ? entry.Bank : WithCustomBinding(entry.Bank, "记账信息");
            if (binding == "canonical")
            {
                var column = bank.FlowColumns.Single(column => column.Name == "记账信息");
                bank.FlowColumns.Remove(column);
                bank.FlowColumns.Add(new ColumnDefinition { Name = column.Name, Field = nameof(FlowRecord.TradeExplain), Type = "Text", Order = column.Order });
            }
            var expected = new[] { "0251200612", "0000000123", "", "0000000000" };
            var rows = expected.Select((value, index) =>
            {
                var row = new FlowRecord
                {
                    AccountTime = new DateTime(2026, 7, 22, 9, index, 0), TradeMoney = index % 2 == 0 ? 123.45 : -23.45,
                    Balance = 1000 + index, ProductBrief = "摘要保持独立", ProductName = "网银互联",
                    Usage = "用途保持独立", Remark = "附言保持独立", TradeExplain = "隐藏旧值不能借用", IsDocumentImported = index % 2 == 1
                };
                PutColumn(bank, row, "记账信息", value);
                return row;
            }).ToArray();
            var user = Context(entry, rows[0]).BankUser;
            var before = JsonSerializer.Serialize(rows);
            var path = Path.Combine(Output, "icbc-corporate-posting-" + binding + ".xlsx");
            service.ExportFlowRecords(path, rows, bank, user);
            Equal(before, JsonSerializer.Serialize(rows), "Excel导出不得修改原流水");
            CheckPostingCells(path, expected);
            CheckImport(service.ImportFlowRecords(path, bank, user), expected);

            // An independently edited cell checks file imports separately from
            // the export/import round trip, including codes with leading zeroes.
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!;
                XDocument xml;
                using (var input = sheet.Open()) xml = XDocument.Load(input);
                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                var cell = xml.Descendants(ns + "c").Single(cell => (string?)cell.Attribute("r") == "K4");
                cell.SetAttributeValue("t", "inlineStr");
                cell.ReplaceNodes(new XElement(ns + "is", new XElement(ns + "t", "0000345678")));
                using var output = sheet.Open(); output.SetLength(0); xml.Save(output);
            }
            var externalExpected = new[] { "0000345678", expected[1], expected[2], expected[3] };
            CheckImport(service.ImportFlowRecords(path, bank, user), externalExpected);
            Console.WriteLine($"PASS ICBC corporate Excel {binding}: visible values, blanks, leading zeros, independent file import, print bridge");

            void CheckImport(IReadOnlyList<FlowRecord> imported, string[] values)
            {
                Equal(rows.Length.ToString(), imported.Count.ToString(), "Excel流水条数");
                for (var index = 0; index < rows.Length; index++)
                {
                    Equal(values[index], ColumnValue(bank, imported[index], "记账信息"), "导入应写回明细实际字段");
                    Equal(values[index], imported[index].TradeExplain, "导入同步打印字段");
                    Equal(rows[index].TradeMoney.ToString(), imported[index].TradeMoney.ToString(), "交易金额不变");
                    Equal(rows[index].Balance.ToString(), imported[index].Balance.ToString(), "账户余额不变");
                    Equal(rows[index].AccountTime.ToString(), imported[index].AccountTime.ToString(), "记账日期不变");
                    Equal(rows[index].ProductBrief, imported[index].ProductBrief, "摘要不串列");
                    Equal(rows[index].Usage, imported[index].Usage, "用途不串列");
                    Equal(rows[index].Remark, imported[index].Remark, "附言不串列");
                    if (!imported[index].IsDocumentImported) throw new Exception("导入标识丢失");
                    foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
                        Equal(values[index], Value(Convert(Context(new Entry(bank, entry.Template), imported[index]), exporter)[0]!, "TradeExplain"), "Excel导入后的打印记账信息");
                }
                var reexportPath = Path.Combine(Output, "icbc-corporate-posting-" + binding + "-reexport.xlsx");
                service.ExportFlowRecords(reexportPath, imported, bank, user);
                CheckPostingCells(reexportPath, values);
            }
        }

        static void CheckPostingCells(string path, string[] expected)
        {
            using var archive = ZipFile.OpenRead(path);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            using var strings = archive.GetEntry("xl/sharedStrings.xml")!.Open();
            var shared = XDocument.Load(strings).Descendants(ns + "si").Select(item => string.Concat(item.Descendants(ns + "t").Select(text => text.Value))).ToArray();
            using var input = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
            var cells = XDocument.Load(input).Descendants(ns + "c").ToDictionary(cell => (string)cell.Attribute("r")!);
            Equal("记账信息", Read("K3"), "固定Excel表头及列位置不变");
            for (var index = 0; index < expected.Length; index++) Equal(expected[index], Read("K" + (index + 4)), "实际Excel单元格值必须与明细一致");
            string Read(string address)
            {
                if (!cells.TryGetValue(address, out var cell)) return "";
                var type = (string?)cell.Attribute("t");
                if (type == "s") return shared[int.Parse(cell.Element(ns + "v")!.Value)];
                if (type == "inlineStr") return string.Concat(cell.Descendants(ns + "t").Select(text => text.Value));
                throw new Exception("记账信息必须按文本保存: " + address);
            }
        }
    }
}
