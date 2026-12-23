using CommunityToolkit.Mvvm.Input;

namespace OmniKami.App.Models;

/// <summary>A button and what it does now.</summary>
public sealed class Choice(string text, Func<Task> press)
{
    public Choice(string text, Action press) : this(text, () => { press(); return Task.CompletedTask; }) { }
    public string Text { get; } = text;
    public IAsyncRelayCommand Press { get; } = new AsyncRelayCommand(press, AsyncRelayCommandOptions.AllowConcurrentExecutions);
}

/// <summary>Something to read, and what can be done with it.</summary>
/// <param name="Changes">What would change, or what has.</param>
/// <param name="Stands">Whether it still makes sense, if it is about how a game is now. Null for always.</param>
public sealed record Page(string Title, string Text, Choice Main, Choice? Left = null, Choice? Right = null, IReadOnlyList<Changes>? Changes = null, Func<bool>? Stands = null);

/// <param name="What">A line each.</param>
public sealed record Changes(string When, string What);
