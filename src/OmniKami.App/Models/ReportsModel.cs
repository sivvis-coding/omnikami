using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Reports;

namespace OmniKami.App.Models;

public sealed record ReportRow(Report Report)
{
    public string Id => Report.Id;
    public string Name => Report.Headline;
    public string When => Report.When.LocalDateTime is var when && when.Date == DateTime.Today ? $"Hoy, {when:H:mm}" : $"{when:d 'de' MMMM, H:mm}";
    public bool Published => Report.Url is not null;
}

/// <summary>What the player is in the middle of. Each one has its own buttons.</summary>
public enum Doing { Nothing, Publishing, Deleting, Joining, Talking, Sending }

/// <summary>What was noted while playing: to correct it, put two together, delete it or publish it.</summary>
public sealed partial class ReportsModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly ListenModel _voice;
    private readonly Action<string> _say;
    private readonly GitHub _gitHub;

    [ObservableProperty] public partial IReadOnlyList<ReportRow> Rows { get; private set; } = [];
    [ObservableProperty] public partial ReportRow? Selected { get; set; }
    [ObservableProperty] public partial Doing Doing { get; private set; }
    private readonly List<Report> _published = []; // they stay until the player leaves
    private Report? _joining;

    public ReportsModel(GameHub hub, ListenModel voice, Action<string> say)
    {
        (_hub, _voice, _say, _gitHub) = (hub, voice, say, new(hub.Reports, hub.Handheld.GitHub));
        Refresh();
    }

    public ListenModel Voice => _voice;
    public bool IsEmpty => Rows.Count == 0;
    public bool HasSelected => Selected is not null;
    public string Title => Selected?.Name ?? "";
    public string Facts => string.Join('\n', Selected?.Report.Facts ?? []);
    public string Text
    {
        get => Selected?.Report.Text ?? "";
        set { if (Selected is { } row && value.Trim() is { Length: > 0 } text && text != Text) Correct(row.Report, text); else OnPropertyChanged(); }
    }

    // What there is to press.
    public bool CanAct => Doing == Doing.Nothing && Selected is { Published: false };
    public bool CanJoin => CanAct && Rows.Count(r => !r.Published) > 1;
    public bool IsPublished => Doing == Doing.Nothing && Selected is { Published: true };
    public bool IsTalking => Doing == Doing.Talking;
    public bool IsReading => HasSelected && !IsTalking;
    public bool IsAsking => Question.Length > 0;
    public bool CanSayYes => IsAsking && (Doing != Doing.Joining || Selected is { Published: false } other && other.Id != _joining!.Id);
    public string Question => Doing switch
    {
        Doing.Publishing => $"Lo verá cualquiera en github.com/{GitHub.Repository}, con tu cuenta de GitHub. ¿Lo publico?",
        Doing.Deleting => "¿Lo borro? No se puede recuperar.",
        Doing.Joining => $"Elige en la lista el que va con «{_joining!.Headline}».",
        _ => "",
    };
    public string Yes => Doing switch { Doing.Publishing => "Sí, publicarlo", Doing.Deleting => "Sí, borrarlo", _ => "Juntar los dos" };
    public bool IsSending => Doing == Doing.Sending;

    partial void OnSelectedChanged(ReportRow? value)
    {
        if (Doing is Doing.Publishing or Doing.Deleting) Doing = Doing.Nothing; // the question was about another one
        OnPropertyChanged(string.Empty);
    }
    partial void OnDoingChanged(Doing value) => OnPropertyChanged(string.Empty);

    [RelayCommand] private void Publish() => Doing = Doing.Publishing;
    [RelayCommand] private void Delete() => Doing = Doing.Deleting;
    [RelayCommand] private void Join() { _joining = Selected!.Report; Doing = Doing.Joining; }
    [RelayCommand]
    public void Stop()
    {
        if (IsTalking) _voice.GiveUp();
        else if (Doing != Doing.Sending) Doing = Doing.Nothing;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SayYes()
    {
        if (Selected?.Report is not { } report || !CanSayYes) return;
        var asked = Doing;
        Doing = asked == Doing.Publishing ? Doing.Sending : Doing.Nothing;
        string? stay = null;
        try
        {
            if (asked == Doing.Publishing)
            {
                _published.Add(await Task.Run(() => _gitHub.Publish(report, CancellationToken.None)));
                _say("Publicado. Gracias.");
            }
            else if (asked == Doing.Deleting) _hub.Reports.Delete(report);
            else if (asked == Doing.Joining) stay = _hub.Reports.Join(_joining!, report).Id;
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Doing = Doing.Nothing;
        Refresh(stay);
    }

    [RelayCommand] private void OpenIssue() { if (Selected?.Report.Url is { } url) _hub.Handheld.OpenPage(url); }

    /// <summary>Changes what it says for what the player says now.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task SayAgain()
    {
        if (IsTalking) { _voice.PressFirst(); return; }
        if (!CanAct) return;
        var report = Selected!.Report;
        Doing = Doing.Talking;
        var words = await _voice.Listen("¿Qué ha fallado?", $"Lo que digas ahora sustituye a «{Title}».", TimeSpan.FromSeconds(2));
        _voice.Leave(); // this window may stay open for hours, and what understands speech takes a lot of memory
        Doing = Doing.Nothing;
        if (words is not null) Correct(report, words);
    }

    private void Correct(Report report, string text)
    {
        try { _hub.Reports.Keep(report with { Text = text, Title = null }); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    // Always from the disk, which is what knows if one may be on GitHub already.
    public void Refresh(string? stay = null)
    {
        var keep = stay ?? Selected?.Id;
        int at = Math.Max(0, Rows.ToList().FindIndex(r => r.Id == keep));
        Rows = [.. _hub.Reports.Pending().Concat(_published).OrderBy(r => r.When).Select(r => new ReportRow(r))];
        Selected = Rows.FirstOrDefault(r => r.Id == keep) ?? Rows.ElementAtOrDefault(Math.Min(at, Rows.Count - 1));
        OnPropertyChanged(string.Empty);
    }
}
