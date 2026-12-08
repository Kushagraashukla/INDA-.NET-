using Inventory.Infrastructure.Persistence;

namespace Inventory.UnitTests.Infrastructure;

public sealed class DatabaseOptionsTests
{
    private static readonly string BaseDirectory = Path.Combine(Path.GetTempPath(), "inventory-base");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_path_is_rejected(string path)
    {
        var options = new DatabaseOptions { Path = path };

        var ex = Assert.Throws<InvalidOperationException>(() => options.ResolveFullPath(BaseDirectory));
        Assert.Contains("Database:Path", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Relative_path_is_resolved_against_the_base_directory()
    {
        var options = new DatabaseOptions { Path = Path.Combine(".data", "inventory.db") };

        Assert.Equal(Path.Combine(BaseDirectory, ".data", "inventory.db"), options.ResolveFullPath(BaseDirectory));
    }

    [Fact]
    public void Absolute_path_is_kept()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "elsewhere", "inventory.db");
        var options = new DatabaseOptions { Path = absolute };

        Assert.Equal(absolute, options.ResolveFullPath(BaseDirectory));
    }

    [Fact]
    public void Environment_variables_are_expanded()
    {
        var options = new DatabaseOptions { Path = Path.Combine("%TEMP%", "inventory.db") };
        var expected = Path.GetFullPath(Path.Combine(Environment.GetEnvironmentVariable("TEMP")!, "inventory.db"));

        Assert.Equal(expected, options.ResolveFullPath(BaseDirectory));
    }
}
