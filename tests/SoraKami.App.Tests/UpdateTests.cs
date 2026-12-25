using System.Net;
using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Updates;

namespace SoraKami.App.Tests;

public sealed class UpdateTests : HttpMessageHandler
{
    private static readonly byte[] New = [1, 2, 3];
    private readonly Stage _s = new();
    private readonly string _exe;
    private int _asked;
    private readonly List<string> _gaveWay = [];
    private bool _offline;
    private Action _during = () => { };

    public UpdateTests()
    {
        _exe = Path.Combine(_s.Root, "SoraKami.exe");
        File.WriteAllText(_exe, "old");
        _s.Handheld.Updates = new(new(this), "0.1.9", _exe, Path.Combine(_s.Root, "update"), _ => { _during(); return Task.FromResult(true); });
        _s.Handheld.GaveWay = _gaveWay.Add;
    }

    protected override void Dispose(bool disposing) { _s.Dispose(); base.Dispose(disposing); }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage asked, CancellationToken stop)
    {
        if (_offline) throw new HttpRequestException("offline");
        if (asked.RequestUri!.Host != "api.github.com") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(New) });
        _asked++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""
            [{"tag_name":"v0.1.10","assets":[{"name":"SoraKami.exe","size":3,"digest":"sha256:{{Convert.ToHexString(SHA256.HashData(New))}}",
            "browser_download_url":"https://github.com/sivvis-coding/omnikami/releases/download/v0.1.10/SoraKami.exe"}]}]
            """) });
    }

    private UpdateModel Model => _s.Main.Library.Update;
    private Button? Shown => _s.Window!.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && b.Command == Model.InstallCommand);

    [AvaloniaFact]
    public async Task One_button_does_it_all()
    {
        _s.Show();
        _s.Until(() => Shown is not null);
        Assert.StartsWith("Hay una versión nueva de SoraKami, la 0.1.10.", Model.Text);
        Assert.Equal("Actualizar", Shown!.Content);
        _s.Shot("update");
        bool quit = false;
        _s.Main.Settings.QuitAsked += () => quit = true;
        await Model.InstallCommand.ExecuteAsync(null);
        Assert.Equal(New, File.ReadAllBytes(_gaveWay.Single()));
        Assert.True(quit);
        Assert.Equal("old", File.ReadAllText(_exe)); // that is for the new one to do
    }

    [AvaloniaFact]
    public async Task With_a_game_open_it_waits()
    {
        _s.Show();
        _s.Until(() => Shown is not null);
        _s.StartGame("Plain");
        await Model.InstallCommand.ExecuteAsync(null);
        Assert.StartsWith("Cierra antes el juego", Model.Text);
        Assert.False(File.Exists(_exe + ".new"));

        _s.CloseGame();
        _during = () => { _s.Handheld.Running.Add(new(7, Path.Combine(_s.Root, "steam", "Plain", "bin", "Plain.exe"), 1, true, true)); _s.Hub.Tick(); }; // while it was coming
        await Model.InstallCommand.ExecuteAsync(null);
        Assert.Empty(_gaveWay);
        Assert.Contains("está lista", Model.Text);
        _s.CloseGame();
        await Model.InstallCommand.ExecuteAsync(null);
        Assert.Single(_gaveWay);
    }

    [AvaloniaFact]
    public async Task Looks_now_and_then_and_is_quiet_without_a_connection()
    {
        var clock = new Clock();
        var model = new UpdateModel(_s.Hub, a => a(), _ => { }, clock);
        _offline = true;
        await model.Look();
        Assert.Equal("", model.Text);
        _offline = false;
        clock.Now += TimeSpan.FromMinutes(2); // soon again, as nothing is known yet
        await model.Look();
        Assert.NotEqual("", model.Text);
        clock.Now += TimeSpan.FromHours(1);
        await model.Look();
        Assert.Equal(1, _asked);
        clock.Now += TimeSpan.FromHours(6);
        await model.Look();
        Assert.Equal(2, _asked);
    }

    [AvaloniaFact]
    public async Task A_failure_is_said_and_can_be_tried_again()
    {
        _s.Show();
        _s.Until(() => Shown is not null);
        _offline = true;
        await Model.InstallCommand.ExecuteAsync(null);
        Assert.Contains("Mira la conexión", Model.Text);
        Assert.False(Model.Busy);
        _offline = false;
        await Model.InstallCommand.ExecuteAsync(null);
        Assert.Single(_gaveWay);
    }

    [AvaloniaFact]
    public void Out_of_sight_it_asks_nothing()
    {
        var hidden = new MainModel(_s.Hub, _s.Voice, a => a()) { Shown = false };
        Assert.Equal(0, _asked);
        hidden.Shown = true;
        Assert.Equal(1, _asked);
    }

    [AvaloniaFact]
    public void It_says_when_the_new_one_could_not_take_its_place()
    {
        _s.Show();
        Model.Failed();
        _s.Settle();
        Assert.StartsWith("No he podido cambiar de versión", _s.Main.Toast);
    }

    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
