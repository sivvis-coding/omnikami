using OmniKami.Games;
using OmniKami.Performance;
using OmniKami.Windows;

namespace OmniKami.App.Models;

/// <summary>
/// Changing the open game by talking, a page at a time: what to agree on, doing it, taking it back, and whether it has helped.
/// Nothing changes until the player presses a button, except a limit that they have asked for in so many words and that the driver
/// can put by itself.
/// </summary>
/// <param name="say">Something to tell the player that does not take the place of the page.</param>
/// <param name="tell">Shows a page and reads it. Null for the one at the beginning.</param>
/// <param name="speak">The button to say something.</param>
public sealed class Tuning(GameHub hub, Action<string> say, Func<Page?, Task> tell, Choice speak)
{
    /// <param name="alone">There is nobody else to ask unless the player decides to.</param>
    /// <param name="claude">The button to ask Claude for the same, given what the player has already seen.</param>
    /// <returns>Null if it is for somebody who understands it better.</returns>
    public Page? Obey(KnownGame game, string words, bool alone, Func<string?, Choice> claude)
    {
        var title = $"«{words}»";
        return Orders.Understand(words) switch
        {
            Order.Cap { Fps: var fps } => Limit(game, title, fps),
            Order.Help { Symptom: var symptom } => Help(game, title, symptom, alone, claude),
            Order.Undo when !hub.CanUndo(game) => new(title, "No he cambiado nada en este juego.", speak),
            Order.Undo => new(title, $"Vuelve a como estaba todo lo que he cambiado en {game.Profile.Name}: el límite, el driver y sus gráficos. Los mods se quedan.",
                To(game, "Deshacer todo", () => Done(title, hub.Undo(game))), Right: No, Stands: Stands(game)),
            _ => null,
        };
    }

    /// <summary>What would change, for the player to say yes or no.</summary>
    public Page Agree(KnownGame game, string title, string text, Proposal proposal, Situation now, Choice? left = null) =>
        new(title, text, To(game, "Aplicar", () => Carry(game, title, proposal, now)), left, No, ChangesOf(game, proposal, now), Stands(game));

    public IReadOnlyList<Changes> ChangesOf(KnownGame game, Proposal proposal, Situation now)
    {
        var (atOnce, later) = Proposals.Changes(proposal, now);
        // Game folders are written by anybody, so the player gets to see which file it is.
        var file = later.Count > 0 ? Path.GetFileName(hub.SettingsOf(game)?.Where) : null;
        return [.. new Changes[] { new("Al momento", string.Join('\n', atOnce)), new($"Al cerrar el juego, en {file}", string.Join('\n', later)) }.Where(c => c.What.Length > 0)];
    }

    /// <summary>What Claude is going to propose, for the game as it is now.</summary>
    /// <param name="game">Null if none is open.</param>
    public Offer Offer(KnownGame? game) => new(hub, this, say, game);

    /// <summary>Whether the last change has helped. Null while it cannot be told.</summary>
    public Page? Verdict(KnownGame game)
    {
        if (hub.Judge(game) is not { } outcome || hub.Saved(game.Profile.Id).Trial is not { } trial) return null;
        var keep = To(game, "Me lo quedo", () => { hub.Keep(game); return new(outcome.Title, "Vale, se queda así.", speak); });
        var back = To(game, "Deshacer", () =>
        {
            hub.TakeBack(game);
            return Back(game, outcome.Title, "Vuelve a estar como antes de ese cambio." + (trial.OldSet.Count > 0 ? " Los gráficos del juego, en cuanto lo cierres." : ""));
        });
        return new(outcome.Title, outcome.Text, outcome.Good ? keep : back, outcome.Good ? back : keep, Changes: [new("Lo que cambiaste", string.Join('\n', trial.What))], Stands: Stands(game));
    }

    // --- what the player asks for ---

    private Page Limit(KnownGame game, string title, int? fps)
    {
        var now = hub.SituationOf(game, say);
        var done = fps is { } to ? $"Límite a {to}." : "Sin límite de FPS.";
        if (Proposals.Limit(fps, now) is { } proposal)
            return proposal.Set.Count > 0 ? Agree(game, title, Proposals.Mind(proposal, now), proposal, now) : Carry(game, title, proposal, now, done);
        hub.SetPlan(game, now.Plan); // that is the one there was, but it may have been lowered since, or changed by somebody else
        return Done(title, Failed ?? done);
    }

    /// <summary>One idea at a time, so that the player can tell which one helps.</summary>
    private Page? Help(KnownGame game, string title, Symptom symptom, bool alone, Func<string?, Choice> claude)
    {
        var now = hub.SituationOf(game, say);
        var all = Advisor.Advise(now, symptom);
        var ideas = all.Select(a => (Advice: a, What: Proposal.Of(a, symptom, now))).Where(i => i.What is not null).ToArray();
        if (ideas.Length > 0) return Idea(0);
        return !alone ? null
            : new(title, $"No me queda nada que cambiar desde aquí.{(now.Stats.Frames > 0 ? $" {Diagnosis.WhatLimits(now.Stats, now.Target)}" : "")}{(all.Count > 0 ? " En la pestaña FPS tienes más ideas." : "")}", speak, claude(null));

        Page Idea(int i)
        {
            var (advice, what) = ideas[i];
            return Agree(game, title, $"{advice.Title}. {advice.Why}{(advice.Tested ? "" : " Está por probar en esta consola.")}", what!, now,
                i + 1 < ideas.Length ? To(game, "Otra idea", () => Idea(i + 1)) : claude($"Ideas de OmniKami que ya ha visto y no quiere: {string.Join("; ", ideas.Select(x => x.Advice.Title))}."));
        }
    }

    // --- doing it ---

    private Page Carry(KnownGame game, string title, Proposal proposal, Situation now, string? done = null)
    {
        bool soon = hub.Session is not { WithThis.Seconds: >= 60 * Trial.Enough };
        var before = hub.Carry(game, proposal, now);
        bool atOnce = proposal.Plan != before.Plan, later = proposal.Set.Count > 0;
        var failed = atOnce ? Failed : null;
        if (failed is not null) hub.Keep(game); // there is nothing to judge
        string[] all = failed is not null ? [failed, later ? "Los gráficos del juego sí los cambio, en cuanto lo cierres." : ""]
            : done is not null ? [done] :
            [
                !later ? "Hecho." : atOnce ? "Hecho. Lo que falta, en cuanto cierres el juego." : "Apuntado. Lo cambio en cuanto cierres el juego.",
                Proposals.Mind(proposal, now),
                hub.Saved(game.Profile.Id).Trial is not null ? later ? "La próxima vez que juegues te digo si ha mejorado." : "Juega unos minutos, vuelve a abrirme y te digo si ha mejorado."
                    : hub.Handheld.Permission() != Permission.Granted ? "No podré decirte si mejora: falta el permiso para medir, que está en la pestaña FPS."
                    : soon && proposal.Goal != Goal.Other ? "No podré decirte si mejora, porque aún no sé bien cómo iba." : "",
            ];
        return Done(title, string.Join(' ', all.Where(t => t.Length > 0))) with { Left = To(game, "Deshacer", () => { hub.Return(game, before); return Back(game, title, "Como estaba."); }), Stands = Stands(game) };
    }

    /// <summary>After taking something back. If the driver does not obey, it can be tried again.</summary>
    private Page Back(KnownGame game, string title, string text)
    {
        if (hub.Session?.Failed is not { } why) return Done(title, text);
        return Done(title, why) with { Left = To(game, "Deshacer", () => { hub.Return(game, hub.Saved(game.Profile.Id)); return Back(game, title, text); }), Stands = Stands(game) };
    }

    /// <summary>Why the driver has not obeyed.</summary>
    private string? Failed => hub.Handheld.Driver is null ? "No encuentro el driver de AMD, y sin él no puedo hacerlo." : hub.Session?.Failed;

    private Page Done(string title, string text)
    {
        hub.Remember(text);
        return new(title, text, speak);
    }

    private Choice No => new("No", () => tell(null));

    /// <summary>A button that does something with the game as it is now, and what to read after that.</summary>
    private Choice To(KnownGame game, string text, Func<Page> next)
    {
        var stands = Stands(game);
        return new(text, () =>
        {
            Page page;
            try { page = stands() ? next() : new("Algo ha cambiado", "El juego ya no está como cuando lo hablamos, así que no he tocado nada. Pídemelo otra vez.", speak); }
            catch (Exception e) when (Trouble.Expected(e)) { page = new("No ha podido ser", Trouble.Text(e), speak, To(game, text, next), Stands: Stands(game)); }
            return tell(page);
        });
    }

    private Func<bool> Stands(KnownGame game)
    {
        var saved = hub.Saved(game.Profile.Id);
        return () => hub.Stands(game, saved);
    }
}
