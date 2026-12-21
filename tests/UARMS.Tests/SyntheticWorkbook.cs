using System.IO.Compression;
using System.Security;
using System.Text;

namespace UARMS.Tests;

internal static class SyntheticWorkbook
{
    public static byte[] Create(params (string Name,string Code)[] rows)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            Add(zip,"[Content_Types].xml","""<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            Add(zip,"_rels/.rels","""<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Add(zip,"xl/workbook.xml","""<?xml version="1.0"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="قائمة" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Add(zip,"xl/_rels/workbook.xml.rels","""<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");
            var sheet = new StringBuilder("""<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
            for(int i=0;i<rows.Length;i++)
            {
                int r=i+1;
                sheet.Append($"<row r=\"{r}\"><c r=\"A{r}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(rows[i].Name)}</t></is></c><c r=\"B{r}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(rows[i].Code)}</t></is></c></row>");
            }
            sheet.Append("</sheetData></worksheet>");
            Add(zip,"xl/worksheets/sheet1.xml",sheet.ToString());
        }
        return output.ToArray();
    }
    private static void Add(ZipArchive zip,string name,string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false));
        writer.Write(content);
    }
}
