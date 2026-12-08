using Inventory.Api.Hosting;

namespace Inventory.UnitTests.Api;

public sealed class ApiHostOptionsTests
{
    [Fact]
    public void Default_port_is_valid()
    {
        var options = new ApiHostOptions();

        options.Validate();

        Assert.Equal(ApiHostOptions.DefaultPort, options.Port);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Out_of_range_port_is_rejected(int port)
    {
        var options = new ApiHostOptions { Port = port };

        Assert.Throws<InvalidOperationException>(options.Validate);
    }
}
