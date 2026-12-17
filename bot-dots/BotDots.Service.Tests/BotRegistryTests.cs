using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace BotDots.Service.Tests;

public class BotRegistryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

    private static BotRegistry Registry(int max = 2) =>
        new(new FakeServer(), new FakeTime(Now),
            Options.Create(new BotDotsOptions { ServiceSecret = "s", ServiceToken = "t", MaxBots = max }),
            NullLogger<BotRegistry>.Instance);

    // Far in the future, so the bot just waits and never touches the fake server during the test.
    private static (BotInstruction, RouteMovement) Bot(string id)
    {
        var instruction = Routes.Instruction(id, startAt: Now.AddHours(10));
        return (instruction, instruction.Validate(Now, out _)!);
    }

    [Fact]
    public void ARepeatOfTheSameBotId_DoesNothing()
    {
        var registry = Registry();
        var (instruction, movement) = Bot("a");

        Assert.Equal(StartOutcome.Started, registry.Start(instruction, movement));
        Assert.Equal(StartOutcome.AlreadyExists, registry.Start(instruction, movement));
        Assert.Single(registry.List());
    }

    [Fact]
    public void ThereIsACapOnBotsRunningAtOnce()
    {
        var registry = Registry(max: 2);
        foreach (var id in new[] { "a", "b" })
        {
            var (i, m) = Bot(id);
            Assert.Equal(StartOutcome.Started, registry.Start(i, m));
        }

        var (third, movement) = Bot("c");
        Assert.Equal(StartOutcome.AtCapacity, registry.Start(third, movement));
    }

    [Fact]
    public void Stop_CancelsABot_AndIsFalseForAnUnknownOne()
    {
        var registry = Registry();
        var (i, m) = Bot("a");
        registry.Start(i, m);

        Assert.True(registry.Stop("a"));
        Assert.False(registry.Stop("nope"));
    }
}
