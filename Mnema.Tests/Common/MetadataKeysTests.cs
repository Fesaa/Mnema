using Mnema.Common;

namespace Mnema.Tests.Common;

public class MetadataKeysTests
{
    private static readonly IMetadataKey<System.Collections.Generic.List<int>> Numbers = MetadataKeys.Ints("numbers");

    [Fact]
    public void Ints_RoundTrip()
    {
        var bag = new MetadataBag();
        bag.SetKey(Numbers, [1, 20, -3]);

        Assert.Equal(["1", "20", "-3"], bag["numbers"]);
        Assert.Equal([1, 20, -3], bag.GetKey(Numbers));
    }

    [Fact]
    public void Ints_IgnoresValuesThatAreNotNumbers()
    {
        var bag = new MetadataBag();
        bag.SetValue("numbers", "1", "abc", "", "2.5", "3");

        Assert.Equal([1, 3], bag.GetKey(Numbers));
    }

    [Fact]
    public void Ints_Absent_IsEmpty()
    {
        Assert.Empty(new MetadataBag().GetKey(Numbers));
    }
}
