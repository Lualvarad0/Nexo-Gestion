using Nexo.Api.Modules;
using Xunit;

namespace Nexo.Api.IntegrationTests;

public class HealthRulesTests
{
    [Theory]
    [InlineData(true,"mailpit",true)]
    [InlineData(true," LocalHost. ",true)]
    [InlineData(true,"127.0.0.1",true)]
    [InlineData(true,"::1",true)]
    [InlineData(false,"mailpit",false)]
    [InlineData(true,"smtp.example.org",false)]
    public void TestRelay(bool production,string host,bool expected) =>
        Assert.Equal(expected,HealthRules.TestMail(production,host));

    [Theory]
    [InlineData(2.99,"Caído")]
    [InlineData(3,"Aviso")]
    [InlineData(9.99,"Aviso")]
    [InlineData(10,"Operativo")]
    public void FreeSpace(double gb,string expected)=>Assert.Equal(expected,HealthRules.Disk(gb));

    [Fact]
    public void Dependencies()
    {
        Assert.Equal("Aviso",HealthRules.Evolution(false));
        Assert.Equal("Operativo",HealthRules.Evolution(true));
        Assert.Equal("Aviso",HealthRules.Database(true,0));
        Assert.Equal("Aviso",HealthRules.Database(false,1));
        Assert.Equal("Operativo",HealthRules.Database(false,0));
    }

    [Fact]
    public void AvailabilityUsesObservedSamplesOnly()
    {
        Assert.Null(Availability.Percent([]));
        Assert.Equal(66.67,Availability.Percent(["Operativo","Aviso","Caído"]));
        Assert.Equal(0d,Availability.Percent(["Caído"]));
        Assert.Equal(100d,Availability.Percent(["Aviso","Operativo"]));
        Assert.Equal("Caído",Availability.Worst(["Aviso","Caído","Operativo"]));
        Assert.Equal("Aviso",Availability.Worst(["Operativo","Aviso"]));
    }
}
