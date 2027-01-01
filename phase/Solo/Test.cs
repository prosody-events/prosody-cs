public sealed class RunnerOnly
{
    [Xunit.Fact]
    public void Identity() => Xunit.Assert.Equal(4, 2 + 2);
}
