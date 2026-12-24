namespace OmniKami.Performance.Tests;

public class DriverStateTests
{
    [Fact]
    public void None_of_its_options_is_forgotten()
    {
        foreach (var option in typeof(DriverState).GetProperties().Where(p => p.PropertyType == typeof(Setting?)))
        {
            DriverState With(Setting value) { var it = new DriverState(); option.SetValue(it, value); return it; }
            var (ours, another) = (With(new(true, 30)), With(new(true, 60)));
            Assert.Equal((ours, ours, ours), (ours.Or(another), ours.Or(new()), new DriverState().Or(ours)));
            Assert.Equal((ours, null), (new GamePlan(Driver: ours).Without(new()).Driver, new GamePlan(Driver: ours).Without(another).Driver));
        }
    }
}
