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
        using var s = new Summon(() => Calls.Default);
        Assert.Null(s.Held(0x0110, 1000));
        Assert.Null(s.Held(0x0110, 1400));
        Assert.Equal(CallFor.Open, s.Held(0x0110, 1500));
        Assert.Null(s.Held(0x0110, 3000));
        Assert.Null(s.Held(0x0010, 3100));
        Assert.Null(s.Held(0x0110, 3200));
        Assert.Equal(CallFor.Open, s.Held(0x0110, 3700));
    }

    [Fact]
    public void One_button_alone_belongs_to_the_game()
    {
        using var s = new Summon(() => Calls.Default);
        Assert.Null(s.Held(0x0010, 1000));
        Assert.Null(s.Held(0x0010, 9000));
    }

    [Fact]
    public void The_player_may_change_them()
    {
        var with = Calls.Default;
        using var s = new Summon(() => with);
        Assert.Null(s.Held(0x0C20, 1000));
        with = new(new Call(0x0C20));
        Assert.Null(s.Held(0x0C20, 9000));
        Assert.Null(s.Held(0x0420, 9400)); // one of the three is missing
        Assert.Null(s.Held(0x0C20, 9600));
        Assert.Equal(CallFor.Open, s.Held(0x0C20, 10100));
        with = new(new Call(0, 0x78));
        Assert.Null(s.Held(0, 10200)); // a key does not come from the gamepad
        Assert.Null(s.Held(0, 19000));
    }

    [Fact]
    public void Choosing_them_waits_until_all_are_down()
    {
        using var s = new Summon(() => Calls.Default);
        Assert.Null(s.Kept(0x1000, 1000)); // the A that was pressed to begin
        Assert.Null(s.Kept(0x1000, 9000));
        Assert.Null(s.Kept(0x0020, 9100));
        Assert.Null(s.Kept(0x0220, 9550));
        Assert.Null(s.Kept(0x0220, 10000));
        Assert.Equal(new Call(0x0220), s.Kept(0x0220, 10050));
    }

    [Theory]
    [InlineData(0x0110, 0, 0, true)]
    [InlineData(0x0100, 0, 0, false)] // one button is of the game
    [InlineData(0, 0, 0, false)]
    [InlineData(0, 0x78, 0, true)] // F9
    [InlineData(0, 0x87, 0, true)] // F24
    [InlineData(0, 'W', 0, false)]
    [InlineData(0, 'W', Call.Shift, false)]
    [InlineData(0, 'W', Call.Ctrl | Call.Shift, true)]
    [InlineData(0, 0x0D, Call.Alt, false)] // the program itself needs Enter
    [InlineData(0x0110, 0x78, 0, false)]
    [InlineData(0, 0x78, 99, false)]
    public void Not_everything_can_be_chosen(int buttons, int key, int with, bool fine) => Assert.Equal(fine, new Call((ushort)buttons, key, with).IsFine);

    [Fact]
    public void Each_one_calls_for_its_own()
    {
        using var s = new Summon(() => new(Call.Default, new(0x0210)));
        Assert.Null(s.Held(0x0210, 1000));
        Assert.Equal(CallFor.Talk, s.Held(0x0210, 1500));
        Assert.Null(s.Held(0x0210, 9000)); // once, until they are let go
        Assert.Null(s.Held(0x0110, 9100));
        Assert.Equal(CallFor.Open, s.Held(0x0110, 9600));
    }

    [Theory]
    [InlineData(0x0110, 0, 0, true)]
    [InlineData(0x0310, 0, 0, true)] // with those of opening inside
    [InlineData(0x0210, 0, 0, false)] // only one of them is the same
    [InlineData(0, 0x78, 0, false)]
    [InlineData(0, 'O', Call.Ctrl | Call.Alt | Call.Shift, true)]
    public void They_are_told_apart(int buttons, int key, int with, bool clash) => Assert.Equal(clash, Calls.Default.With(CallFor.Talk, new((ushort)buttons, key, with)).Clash);
}
