using System.IO.Compression;
using System.Security;
using System.Text;

namespace UARMS.Tests;

internal static class SyntheticWorkbook
{
    public sealed record Sheet(string Name,IReadOnlyList<string?[]> Rows,IReadOnlyList<string>? Merges=null);
    public static byte[] Create(params (string Name,string Code)[] rows) =>
        CreateSheets(new Sheet("قائمة",rows.Select(r=>new string?[]{r.Name,r.Code}).ToArray()));

    public static byte[] Annual(string year="2025-2026",string firstFinal="45") =>
        CreateSheets(new Sheet("سجل الدرجات",[
            [$"سجل الدرجات للعام الدراسي {year}"],["القسم : علوم الحاسوب"],["المرحلة : الأولى","الدراسة : الصباحية"],
            ["اسم الطالب","الرقم الجامعي","عدد الساعات","3"],[null,null,"المواضيع","رياضيات"],
            [null,null,"المحاولة","السعي السنوي","الامتحان النهائي","الدرجة النهائية"],
            ["طالب تجريبي أول","T-1","د1","0","45",firstFinal],[null,null,"د2",null,"50","50"],[null,null,"ق",null,null,"55"],
            ["طالب تجريبي ثان",null,"د1","25","40","65"],[null,null,"ق",null,null,"65"]
        ],["A7:A9","A10:A11"]));
    public static byte[] CreateSheets(params Sheet[] sheets)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            string overrides=string.Concat(sheets.Select((_,i)=>$"<Override PartName=\"/xl/worksheets/sheet{i+1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"));
            Add(zip,"[Content_Types].xml","""<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>"""+overrides+"</Types>");
            Add(zip,"_rels/.rels","""<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            string tags=string.Concat(sheets.Select((s,i)=>$"<sheet name=\"{SecurityElement.Escape(s.Name)}\" sheetId=\"{i+1}\" r:id=\"rId{i+1}\"/>"));
            Add(zip,"xl/workbook.xml","""<?xml version="1.0"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>"""+tags+"</sheets></workbook>");
            string rels=string.Concat(sheets.Select((_,i)=>$"<Relationship Id=\"rId{i+1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i+1}.xml\"/>"));
            Add(zip,"xl/_rels/workbook.xml.rels","""<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">"""+rels+"</Relationships>");
            for(int n=0;n<sheets.Length;n++)
            {
                var sheet=new StringBuilder("""<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
                for(int i=0;i<sheets[n].Rows.Count;i++)
                {
                    var row=sheets[n].Rows[i];int r=i+1;
                    sheet.Append($"<row r=\"{r}\">");
                    for(int c=0;c<row.Length;c++)if(row[c] is string v)
                        sheet.Append($"<c r=\"{Column(c+1)}{r}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(v)}</t></is></c>");
                    sheet.Append("</row>");
                }
                sheet.Append("</sheetData>");
                if(sheets[n].Merges is { Count:>0 } merges)
                {
                    sheet.Append($"<mergeCells count=\"{merges.Count}\">");
                    foreach(string merge in merges) sheet.Append($"<mergeCell ref=\"{merge}\"/>");
                    sheet.Append("</mergeCells>");
                }
                sheet.Append("</worksheet>");Add(zip,$"xl/worksheets/sheet{n+1}.xml",sheet.ToString());
            }
        }
        return output.ToArray();
    }
    private static string Column(int number)
    {
        string result="";
        while(number>0){number--;result=(char)('A'+number%26)+result;number/=26;}
        return result;
    }
    private static void Add(ZipArchive zip,string name,string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false));
        writer.Write(content);
    }
}
