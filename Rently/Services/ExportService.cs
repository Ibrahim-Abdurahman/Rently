using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public interface IExportService
{
    byte[] Csv(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows);
    byte[] Xlsx(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows);
    (IReadOnlyList<string> Headers, List<IReadOnlyList<string>> Rows) Table(ListDef def, IEnumerable<Row> rows);
}

/// <summary>CSV (formula-injection safe) and real .xlsx (Office Open XML written directly; no third-party library).</summary>
public sealed class ExportService : IExportService
{
    private readonly Fmt _fmt;
    public ExportService(ISettingsService s) { _fmt = new Fmt(s); }

    /// <summary>Prefixes cells that spreadsheet apps would treat as formulas.</summary>
    public static string SafeCell(string? v)
    {
        var s = v ?? "";
        return s.Length > 0 && (s[0] is '=' or '+' or '-' or '@' or '\t' or '\r') && !decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out _) ? "'" + s : s;
    }

    public byte[] Csv(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        var sb = new StringBuilder();
        static string Q(string s) => "\"" + SafeCell(s).Replace("\"", "\"\"") + "\"";
        sb.AppendLine(string.Join(",", headers.Select(Q)));
        foreach (var r in rows) sb.AppendLine(string.Join(",", r.Select(Q)));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public byte[] Xlsx(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string path, string xml)
            {
                var e = zip.CreateEntry(path, CompressionLevel.Fastest);
                using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
            Add("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            Add("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            var name = SecurityElement.Escape(new string(sheetName.Where(c => !"[]:*?/\\".Contains(c)).Take(31).ToArray()));
            Add("xl/workbook.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"{name}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
            Add("xl/styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"2\"><xf fontId=\"0\"/><xf fontId=\"1\" applyFont=\"1\"/></cellXfs></styleSheet>");
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
            void RowXml(IReadOnlyList<string> cells, bool header)
            {
                sb.Append("<row>");
                foreach (var c in cells)
                {
                    var v = c ?? "";
                    var isNumber = !header && v.Length < 16 && (v == "0" || v.StartsWith("0.", StringComparison.Ordinal) || !v.StartsWith('0')) && decimal.TryParse(v, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _);
                    if (isNumber)
                        sb.Append("<c><v>").Append(v).Append("</v></c>");
                    else
                        sb.Append(header ? "<c t=\"inlineStr\" s=\"1\"><is><t>" : "<c t=\"inlineStr\"><is><t>").Append(SecurityElement.Escape(XmlSafe(v))).Append("</t></is></c>");
                }
                sb.Append("</row>");
            }
            RowXml(headers, true);
            foreach (var r in rows) RowXml(r, false);
            sb.Append("</sheetData></worksheet>");
            Add("xl/worksheets/sheet1.xml", sb.ToString());
        }
        return ms.ToArray();
    }

    private static string XmlSafe(string s) => new(s.Where(ch => ch == '\t' || ch == '\n' || ch == '\r' || ch >= 0x20).ToArray());

    /// <summary>Turns list rows into plain-text cells for export, formatting by column kind.</summary>
    public (IReadOnlyList<string> Headers, List<IReadOnlyList<string>> Rows) Table(ListDef def, IEnumerable<Row> rows)
    {
        var cols = def.Columns.Where(c => c.Kind != ColKind.Link || c.Header.Length > 0).ToList();
        var outRows = rows.Select(r => (IReadOnlyList<string>)cols.Select(c => c.Kind switch
        {
            ColKind.Money => r.Dec(c.Key).ToString("0.00", CultureInfo.InvariantCulture),
            ColKind.Number => r.Str(c.Key),
            ColKind.Percent => r.Dec(c.Key).ToString("0.##", CultureInfo.InvariantCulture) + "%",
            ColKind.Date => _fmt.Date(r.DateOrNull(c.Key)),
            ColKind.DateTime => _fmt.DateTime(r.DateOrNull(c.Key)),
            ColKind.Ownership => r.Str(c.Key) == "R" ? "Rently-owned" : "Member-owned",
            ColKind.Bool => r.Bool(c.Key) ? "Yes" : "No",
            _ => r.Str(c.Key)
        }).ToList()).ToList();
        return (cols.Select(c => c.Header).ToList(), outRows);
    }
}
