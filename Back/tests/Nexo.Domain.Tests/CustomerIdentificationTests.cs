using Nexo.Domain.Customers;

namespace Nexo.Domain.Tests;

public sealed class CustomerIdentificationTests
{
    [Theory]
    [InlineData(IdentificationType.Cedula, "0912345675", true, false)]
    [InlineData(IdentificationType.Cedula, "0912345674", false, false)]
    [InlineData(IdentificationType.Cedula, "3012345678", true, false)]
    [InlineData(IdentificationType.Cedula, "0012345675", false, false)]
    [InlineData(IdentificationType.Cedula, "2512345675", false, false)]
    [InlineData(IdentificationType.Cedula, "091234567A", false, false)]
    [InlineData(IdentificationType.Cedula, "0962345675", false, false)]
    [InlineData(IdentificationType.RucNatural, "0912345675001", true, false)]
    [InlineData(IdentificationType.RucNatural, "0912345674001", false, false)]
    [InlineData(IdentificationType.RucNatural, "0912345675000", false, false)]
    [InlineData(IdentificationType.Ruc, "0992345675001", true, false)]
    [InlineData(IdentificationType.Ruc, "0992345674001", true, true)]
    [InlineData(IdentificationType.Ruc, "0992345675000", false, false)]
    [InlineData(IdentificationType.Ruc, "0982345675001", false, false)]
    [InlineData(IdentificationType.Ruc, "1760001550001", true, false)]
    [InlineData(IdentificationType.Ruc, "1760001540001", true, true)]
    [InlineData(IdentificationType.Ruc, "1760001550000", false, false)]
    [InlineData(IdentificationType.ConsumidorFinal, "9999999999999", true, false)]
    [InlineData(IdentificationType.ConsumidorFinal, "9999999999998", false, false)]
    [InlineData(IdentificationType.Pasaporte, "ABC123", true, false)]
    [InlineData(IdentificationType.Exterior, "R123", true, false)]
    public void Check_document(IdentificationType type, string number, bool valid, bool warning)
    {
        var result = CustomerIdentification.Check(type, number);
        Assert.Equal((valid, warning), (result.Valid, result.Warning));
    }
}
