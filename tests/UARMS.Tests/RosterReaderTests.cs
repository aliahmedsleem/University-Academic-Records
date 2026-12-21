using UARMS.ExcelEngine;
using Xunit;

namespace UARMS.Tests;

public class RosterReaderTests
{
    [Fact]
    public void SimpleRosterAllowsMissingCodeAndIgnoresRepeatedHeaders()
    {
        var file = SyntheticWorkbook.Create(("اسم الطالب","الرقم الجامعي"),("طالب تجريبي أول","A-01"),("اسم الطالب","الرقم الجامعي"),("طالب تجريبي ثان",""),("رئيس القسم",""));
        var result = RosterReader.Read(file,"synthetic.xlsx",default);
        Assert.Equal(2,result.Count);
        Assert.Equal("A-01",result[0].Code);
        Assert.Null(result[1].Code);
        Assert.Equal(4,result[1].Row);
    }

    [Fact]
    public void AnnualAttemptsAreNotAdditionalStudents()
    {
        var file = SyntheticWorkbook.Create(("اسم الطالب","الدور"),("طالب تجريبي أول","د1"),("","د2"),("","ق"),("طالب تجريبي ثان","د1"),("تمت مراجعة السجل",""));
        var result = RosterReader.Read(file,"synthetic.xlsx",default);
        Assert.Equal(2,result.Count);
        Assert.All(result,x=>Assert.Null(x.Code));
    }

    [Fact]
    public void AnnualWorkbookWithRepeatedHeadersIgnoresBlankBlocksAndRankingSheets()
    {
        var rows=new List<string?[]>();
        var merges=new List<string>();
        string[] names=["طالب تجريبي اول","طالب تجريبي ثاني","طالب تجريبي ثالث","طالب تجريبي رابع","طالب تجريبي خامس"];
        for(int page=0;page<40;page++)
        {
            rows.Add(["سجل الدرجات السنوي للعام الدراسي 2025-2026"]);
            rows.Add(["القسم : قسم تجريبي"]);
            rows.Add(["المرحلة : الرابعة", "الدراسة : المسائية"]);
            rows.Add([]);
            var credits=new string?[40];credits[2]="الاسم";credits[3]="عدد الساعات";
            var subjects=new string?[40];subjects[3]="المواضيع";
            var fields=new string?[40];fields[3]="المحاولة";
            for(int i=0;i<12;i++)
            {
                int c=4+i*3;
                credits[c]=i<10?"2":"0";subjects[c]=i<10?$"مادة تجريبية {i+1}":null;
                fields[c]="السعي السنوي";fields[c+1]="الامتحان النهائي";fields[c+2]="الدرجة النهائية";
            }
            rows.Add(credits);rows.Add(subjects);rows.Add(fields);
            for(int i=0;i<15;i++)
            {
                int r=rows.Count+1;var name=page==0&&i<names.Length?names[i]:null;
                rows.Add([null,null,name,"د1"]);rows.Add([null,null,null,"د2"]);rows.Add([null,null,null,"ق"]);
                merges.Add($"C{r}:C{r+2}");
            }
        }
        var ranking=new List<string?[]>{new string?[]{"المعدل","الاسم","ت",null,"التسلسل","الاسم","الدرجات"}};
        ranking.AddRange(names.Select(n=>new string?[]{"60",n,"1",null,"1",n,"60"}));
        byte[] file=SyntheticWorkbook.CreateSheets(new("سجل الدرجات",rows,merges),new("الاوائل",ranking),new("ورقة3",[]));
        var inspection=RosterReader.Inspect(file,"synthetic.xlsx",default);
        var selected=Assert.Single(inspection.Tables.Where(x=>x.Eligible));
        Assert.Equal(5,selected.CandidateCount);
        Assert.Equal(595,selected.EmptyBlocks);Assert.Equal(39,selected.RepeatedHeaders);
        Assert.Equal(12,selected.GradeGroups.Count);
        Assert.Equal(10,selected.GradeGroups.Count(g=>g.CourseName is not null));
        Assert.Equal("تجريبي",selected.Department);Assert.Equal("2025-2026",selected.AcademicYear);
        Assert.Equal(0,selected.MissingAttempts);
        Assert.False(inspection.Tables.Single(x=>x.Sheet=="الاوائل").Eligible);
    }

    [Fact]
    public void IndependentSheetsRequireSelectionAndMixedContextsAreBlocked()
    {
        var sheets=SyntheticWorkbook.CreateSheets(
            new("سجل اول",[["القسم : قسم أول"],["اسم الطالب"],["طالب مستقل أول"]]),
            new("سجل ثاني",[["القسم : قسم ثان"],["اسم الطالب"],["طالب مستقل ثان"]]),
            new("مختلط",[["القسم : قسم أول"],["اسم الطالب"],["طالب مستقل ثالث"],["القسم : قسم ثالث"],["اسم الطالب"],["طالب مستقل رابع"]]));
        var result=RosterReader.Inspect(sheets,"synthetic.xlsx",default);
        Assert.Equal(2,result.Tables.Count(t=>t.Eligible));
        Assert.False(result.Tables.Single(t=>t.Sheet=="مختلط").Eligible);
        Assert.Empty(RosterReader.Read(sheets,"synthetic.xlsx",default));
    }

    [Fact]
    public void EmptyAnnualTemplateCannotFallBackToRanking()
    {
        byte[] sample=SyntheticWorkbook.CreateSheets(new("سجل الدرجات",[["اسم الطالب","المحاولة"],[null,"د1"],[null,"د2"],[null,"ق"]]),
            new("الاوائل",[["اسم الطالب"],["طالب وهمي اول"]]));
        Assert.Empty(RosterReader.Read(sample,"synthetic.xlsx",default));
    }
}
