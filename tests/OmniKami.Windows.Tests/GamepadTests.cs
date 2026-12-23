namespace OmniKami.Windows.Tests;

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
