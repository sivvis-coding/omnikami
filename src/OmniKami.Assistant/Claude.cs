using System.Text;
using System.Text.Json;
using OmniKami.Games;

namespace OmniKami.Assistant;

/// <summary>Runs Claude Code, as its maker ships it, with <see cref="Claude.Quietly"/>. Null when it is not installed.</summary>
/// <param name="input">Goes in as if it were typed, once it is known. The program starts at once and waits for it.</param>
/// <param name="line">Gets each line it writes, one at a time, from another thread.</param>
/// <param name="stop">Ends it.</param>
/// <returns>What it complains about, once it has ended.</returns>
public delegate Task<(int Code, string Error)>? RunClaude(IReadOnlyList<string> arguments, Task<string> input, Action<string> line, CancellationToken stop);

/// <summary>Whether Claude can be asked, and who pays for it.</summary>
public enum Access
{
    /// <summary>With the plan of the player.</summary>
    Plan,
    /// <summary>With a key, or an account that pays for what it uses.</summary>
    Apart,
    Missing, SignedOut,
}

public static class Claude
{
    /// <summary>What it needs in its environment to send what it is given and little else: whose account it is and which installation
    /// asks go with everything it sends.</summary>
    public static readonly (string, string)[] Quietly =
    [
        ("CLAUDE_CODE_DISABLE_ATTACHMENTS", "1"), // it would send the file that has its name after an @
        ("CLAUDE_CODE_DISABLE_ENVIRONMENT_INFO", "1"), ("CLAUDE_CODE_DISABLE_CURRENT_DATE", "1"), ("CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC", "1"),
    ];

    /// <exception cref="AssistantException">It does not say, and what to do.</exception>
    public static async Task<Access> Look(RunClaude run, TimeSpan patience, CancellationToken stop)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        end.CancelAfter(patience);
        var said = new StringBuilder();
        if (run(["auth", "status"], Task.FromResult(""), line => said.AppendLine(line), end.Token) is not { } looking) return Access.Missing;
        try
        {
            var (code, error) = await looking.ConfigureAwait(false);
            using var status = Json.Parse(said.ToString());
            if (status?.RootElement is not { } all || all.Find("loggedIn") is null) // one from before it could tell
                throw new AssistantException($"No entiendo lo que dice Claude Code. Abre una terminal, escribe «claude update» y vuelve a probar. Detalle técnico: {error.Trim().Split('\n')[0].Trim()} ({code})");
            return code != 0 ? Access.SignedOut : all.Word("authMethod") == "claude.ai" ? Access.Plan : Access.Apart;
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new AssistantException("Claude Code no responde. Ábrelo una vez en una terminal, mira que funcione y vuelve a probar."); }
    }

    /// <summary>What the player has to do before asking, or to know.</summary>
    public static string WhatToDo(Access access) => access switch
    {
        Access.Missing => "Se instala una sola vez, desde el escritorio. Abre una terminal y escribe:\n\nwinget install Anthropic.ClaudeCode\n\nDespués, en otra terminal, escribe «claude auth login» y entra con tu cuenta.",
        Access.SignedOut => "Sal al escritorio, abre una terminal, escribe «claude auth login» y entra con tu cuenta. Luego vuelve aquí.",
        Access.Apart => "Claude Code no entra con tu plan, sino con una clave o una cuenta de las que pagan por uso. Puede que ahí se cobre cada pregunta.\n\nSi no es lo que quieres, abre una terminal, escribe «claude auth login» y entra con tu plan. Si Windows tiene puesta ANTHROPIC_API_KEY, quítala antes.",
        _ => "",
    };
}

/// <summary>With words for the player.</summary>
/// <param name="found">When it is something to solve before asking again.</param>
public sealed class AssistantException(string message, Access? found = null) : PlayerException(message)
{
    public AssistantException(Access found) : this(Claude.WhatToDo(found), found) { }
    public Access? Found { get; } = found;
}
