using KickbaseAssistant.Domain.Monitoring;

namespace KickbaseAssistant.Domain.Tests.Monitoring;

public class ServerHealthTests
{
    [Fact]
    public void Levels()
    {
        Assert.Equal([ServerLevel.Ok, ServerLevel.Warning, ServerLevel.Critical], new[] { 74.9, 75, 90 }.Select(ServerHealth.Cpu));
        Assert.Equal([ServerLevel.Ok, ServerLevel.Warning, ServerLevel.Critical], new long[] { 84, 85, 95 }.Select(used => ServerHealth.Memory(used, 100)));
        Assert.Equal([ServerLevel.Ok, ServerLevel.Warning, ServerLevel.Critical], new long[] { 79, 80, 90 }.Select(used => ServerHealth.Disk(used, 100)));
        Assert.Equal(ServerLevel.Ok, ServerHealth.Memory(0, 0));
    }
}
