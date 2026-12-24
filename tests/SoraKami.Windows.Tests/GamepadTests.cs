namespace SoraKami.Windows.Tests;

public class GamepadTests
{
    [Fact]
    public void Directions_repeat_while_held_and_buttons_do_not()
    {
        var pad = new Gamepad();
        const ushort down = 0x0002, a = 0x1000;
        Assert.Equal([Pad.Down, Pad.A], pad.Pressed(down | a, 0));
        Assert.Empty(pad.Pressed(down | a, 300));
        Assert.Equal([Pad.Down], pad.Pressed(down | a, 400));
        Assert.Equal([Pad.Down], pad.Pressed(down | a, 520));
        Assert.Empty(pad.Pressed(0, 530));
        Assert.Equal([Pad.A], pad.Pressed(a, 540));
    }

    [Fact]
    public void A_button_still_held_from_the_game_does_nothing_until_released()
    {
        var pad = new Gamepad();
        pad.Reset();
        Assert.Empty(pad.Pressed(0x1000, 0));
        Assert.Empty(pad.Pressed(0, 10));
        Assert.Equal([Pad.A], pad.Pressed(0x1000, 20));
    }
}

public class SummonTests
{
    [Fact]
    public void Both_buttons_have_to_be_held_and_call_only_once()
    {
        using var s = new Summon(() => Combination.MenuLB);
        Assert.False(s.Held(0x0110, 1000));
        Assert.False(s.Held(0x0110, 1400));
        Assert.True(s.Held(0x0110, 1500));
        Assert.False(s.Held(0x0110, 3000));
        Assert.False(s.Held(0x0010, 3100));
        Assert.False(s.Held(0x0110, 3200));
        Assert.True(s.Held(0x0110, 3700));
    }

    [Fact]
    public void One_button_alone_belongs_to_the_game()
    {
        using var s = new Summon(() => Combination.MenuLB);
        Assert.False(s.Held(0x0010, 1000));
        Assert.False(s.Held(0x0010, 9000));
    }

    [Fact]
    public void The_player_may_change_them()
    {
        var with = Combination.MenuLB;
        using var s = new Summon(() => with);
        foreach (var (each, held) in new[] { (Combination.MenuRB, 0x0210), (Combination.ViewLB, 0x0120), (Combination.ViewRB, 0x0220), (Combination.BothSticks, 0x00C0), (Combination.ViewMenu, 0x0030) })
        {
            Assert.False(s.Held((ushort)held, 1000));
            Assert.False(s.Held((ushort)held, 9000)); // not yet
            with = each;
            Assert.False(s.Held((ushort)held, 10000));
            Assert.True(s.Held((ushort)held, 10500));
        }
    }
}
