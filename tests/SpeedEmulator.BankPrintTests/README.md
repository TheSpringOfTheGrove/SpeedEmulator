# Bank print regressions

Read-only synthetic-record tests. They do not save accounts, change bank databases, or restart the running app. The catalog comes from the system-template factory, not the repository method that merges templates into user storage.

From the repository root:

```powershell
dotnet run --project tests/SpeedEmulator.BankPrintTests -c Release -- --scan
dotnet run --project tests/SpeedEmulator.BankPrintTests -c Release -- --boc-fields
dotnet run --project tests/SpeedEmulator.BankPrintTests -c Release -- --abc-fields
dotnet run --project tests/SpeedEmulator.BankPrintTests -c Release -- --restored-fields
dotnet run --project tests/SpeedEmulator.BankPrintTests -c Release -p:UseVendorQuestRuntime=true -- --restored-render

dotnet run --project tests/SpeedEmulator.BankPrintTests -c Release -p:UseVendorQuestRuntime=true -- --icbc-corporate-print --render

dotnet run --project tests/SpeedEmulator.BankPrintTests -c Release -- --icbc-corporate-excel
```

`--icbc-corporate-print` checks the stamp-code resolver and all three bank-user/record converters for the eight ICBC corporate templates. Blank codes receive a random nine-character prefix plus `024`; three-character inputs replace that suffix; complete codes (12 or more characters) remain unchanged. Random prefixes are generated separately for each page and cannot repeat within an export. It also checks business-type column bindings, including imported records, explicit blanks, and custom fields. With `--render`, it verifies four pages across two months for all three paper layouts, covering blank, suffix, full, and longer codes. Electronic seals without editable code text are outside the paper-layout rendering checks.

`--icbc-corporate-excel` checks the actual posting-information cells in exported XLSX files, independent file imports, re-exports, and all three print converters. It covers legacy, custom, and canonical detail bindings; leading zeros, blank cells, and unrelated amount/date/summary fields remain intact. The diagnostic binding snapshot includes all 34 bank categories.

`--restored-fields` covers 34 native field bindings across 31 templates and all three converters, including blanks, imported records, and custom column bindings. Other fields carry deliberately different values to detect cross-column substitution. The local renderer is checked separately for postal corporate summary/note and ICBC salary summary.

`--restored-render` exports 32 mixed populated/blank records per affected template and verifies expected text and source immutability. PDFs and the JSON manifest are diagnostic artifacts under `tmp/pdfs/restored-bank-fields-20261015`. Postal corporate paper has no note column: its bridge value is tested, but PDF tests do not demand an extra column.

Run `python tests/SpeedEmulator.BankPrintTests/verify_restored_fields.py` with `pdfplumber` installed to check the actual PDF field cells, including blank cells and page boundaries. Decorative seal/watermark glyphs are excluded by their different fonts; table text remains checked.

The opt-in `UseVendorQuestRuntime` copies the vendor's matching QuestPDF DLL only into the test project's generated output. The legacy MRT helper references 2026.7.3 while the application's package references 2026.7.1; default test output cannot render those MRT templates. This option does not change application dependencies or release packaging. Without it, the six affected MRT export tests report a dependency load error, while the converter tests remain valid.
