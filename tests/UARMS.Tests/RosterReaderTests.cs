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
}
