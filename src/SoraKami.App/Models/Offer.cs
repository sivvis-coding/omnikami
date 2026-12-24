using SoraKami.Assistant;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.App.Models;

/// <summary>What Claude proposes while it answers, for the game as it was when it was asked.</summary>
/// <param name="game">Null if none is open.</param>
public sealed class Offer(GameHub hub, Tuning tuning, Action<string> say, KnownGame? game)
{
    // Read before the rest: if something changes in between, it no longer stands.
    public SavedGame? Saved { get; } = game is null ? null : hub.Saved(game.Profile.Id);
    private readonly Situation? _now = game is null ? null : hub.SituationOf(game, say);
    private IReadOnlyDictionary<string, string>? _asked; // as Claude has written it
    private Proposal? _proposal;

    public IReadOnlyList<string> Choices => _now is null ? [] : Proposals.Choices(_now);
    public IReadOnlyList<Changes> Changes { get; private set; } = [];

    /// <summary>It may propose something else half way: if the connection is lost, it begins again.</summary>
    /// <exception cref="AssistantException">It is something that cannot be.</exception>
    public void Check(Answer answer)
    {
        if (answer.Proposed is { } it ? _asked is not null && it.SequenceEqual(_asked) : _asked is null) return;
        _asked = answer.Proposed;
        try { _proposal = _asked is null || _now is null ? null : Proposals.Read(_asked, _now); }
        catch (ProposalException e) { throw new AssistantException($"Claude quería un cambio que no puede ser, así que no he tocado nada. {e.Message}"); }
        Changes = _proposal is null ? [] : tuning.ChangesOf(game!, _proposal, _now!); // here and not for each word: it goes to the disk
    }

    /// <param name="left">For whoever wants to say something else instead.</param>
    /// <returns>All there is to say, and the page to agree on it if there is something to agree on.</returns>
    public (string Text, Page? Agree) End(Answer answer, string title, Choice left)
    {
        Check(answer);
        bool late = _proposal is not null && !hub.Stands(game!, Saved!);
        var mind = answer.Proposed is null ? "" : _now is null ? "Para cambiar algo, abre antes el juego." : _proposal is null ? "Ya está todo así: no hay nada que cambiar."
            : late ? "Pero el juego ya no está como cuando me lo has pedido, así que no lo cambio. Pídemelo otra vez." : Proposals.Mind(_proposal, _now);
        // It is heard at the end, and read at the beginning: there may not be room for all, and the player has to know it before saying yes.
        return ($"{answer.Text}\n\n{mind}".Trim(), _proposal is null || late ? null : tuning.Agree(game!, title, $"{mind}\n\n{answer.Text}".Trim(), _proposal, _now!, left));
    }
}
