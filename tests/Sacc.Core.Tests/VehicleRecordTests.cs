using Sacc.Core.Model;

namespace Sacc.Core.Tests;

public class VehicleRecordTests
{
    [Theory]
    [InlineData("BPC_Kinglet_Duster", "Kinglet_Duster")]
    [InlineData("BP_Laika", "Laika")]
    [InlineData("Wolfswagen", "Wolfswagen")]
    [InlineData("", "Vehicle")]
    public void Name_strips_the_blueprint_prefix(string code, string expected) =>
        Assert.Equal(expected, new VehicleRecord { Code = code }.Name);

    [Fact]
    public void Display_appends_the_id_when_there_is_one()
    {
        Assert.Equal("Kinglet_Duster #36045890",
            new VehicleRecord { Code = "BPC_Kinglet_Duster", Id = "36045890" }.Display);
        Assert.Equal("Kinglet_Duster",
            new VehicleRecord { Code = "BPC_Kinglet_Duster", Id = "" }.Display);
    }
}
