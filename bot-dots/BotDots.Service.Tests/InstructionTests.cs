using Xunit;

namespace BotDots.Service.Tests;

public class InstructionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AGoodInstruction_MakesAMovement_StartingNowByDefault()
    {
        var movement = Routes.Instruction().Validate(Now, out var error);

        Assert.Equal("", error);
        Assert.Equal(Now, movement!.StartAt);
    }

    [Fact]
    public void ARaceNumber_CanReplaceInitials()
    {
        var instruction = Routes.Instruction() with { Initials = null, RaceNumber = "142" };
        Assert.NotNull(instruction.Validate(Now, out _));
    }

    public static TheoryData<string, Func<BotInstruction, BotInstruction>> Bad => new()
    {
        { "botId", i => i with { BotId = "has space" } },
        { "botId", i => i with { BotId = null } },
        { "type", i => i with { Type = "wander" } },
        { "joinCode", i => i with { JoinCode = " " } },
        { "initials", i => i with { Initials = null } },
        { "initials", i => i with { Initials = "ABC" } },
        { "pace", i => i with { PaceSecPerKm = 30 } },
        { "pace", i => i with { PaceSecPerKm = null } },
        { "spread", i => i with { SpreadPct = 80 } },
        { "stand", i => i with { EndStillSeconds = 99_999 } },
        { "start", i => i with { StartAt = Now.AddDays(3) } },
        { "gpx", i => i with { Gpx = "" } },
        { "gpx", i => i with { Gpx = "<gpx/>" } },
    };

    [Theory]
    [MemberData(nameof(Bad))]
    public void ABadInstruction_IsRefusedWithAReason(string _, Func<BotInstruction, BotInstruction> spoil)
    {
        Assert.Null(spoil(Routes.Instruction()).Validate(Now, out var error));
        Assert.NotEqual("", error);
    }

    [Fact]
    public void Spread_NudgesThePace_ButTheSameBotIdAlwaysGetsTheSameNudge()
    {
        var a = (Routes.Instruction("runner-a") with { SpreadPct = 10 }).Validate(Now, out _)!;
        var a2 = (Routes.Instruction("runner-a") with { SpreadPct = 10 }).Validate(Now, out _)!;
        var b = (Routes.Instruction("runner-b") with { SpreadPct = 10 }).Validate(Now, out _)!;

        Assert.Equal(a.RunDuration, a2.RunDuration);
        Assert.NotEqual(a.RunDuration, b.RunDuration);
        Assert.InRange(a.RunDuration.TotalSeconds, 360 * 0.9 * 0.99, 360 * 1.1 * 1.01);
    }
}
