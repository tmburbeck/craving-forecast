using CravingForecast.Core.Contracts;

namespace CravingForecast.Core.Presentation;

/// <summary>One chat with Vesta as the web and phone apps show it. It lives only as long as the screen does.</summary>
public sealed class VestaTalk
{
    public sealed record Line(bool Mine, string Text);

    private readonly VestaChatDto _chat;
    private readonly Dictionary<string, VestaSaid> _steps;
    private readonly Stack<(VestaSaid Now, int Lines)> _past = new();
    private readonly List<Line> _log = [];

    public VestaTalk(VestaChatDto chat)
    {
        (_chat, _steps) = (chat, new(chat.Steps));
        Now = Say(chat.Steps[chat.Start]);
    }

    public VestaTime Time => _chat.Time;
    public IReadOnlyList<Line> Log => _log;

    /// <summary>What Vesta said last, and the replies to it.</summary>
    public VestaSaid Now { get; private set; }

    public bool Ended => Now.Replies.Count == 0;
    public bool CanUndo => _past.Count > 0;

    public void Pick(VestaReply reply) => Reply(reply.Text, _steps[reply.Next]);

    /// <param name="answer">What the server made of the typed text.</param>
    public void Typed(string text, VestaChatDto answer)
    {
        foreach (var (id, said) in answer.Steps) _steps[id] = said;
        Reply(text, answer.Steps[answer.Start]);
    }

    public void Undo()
    {
        if (!_past.TryPop(out var before)) return;
        _log.RemoveRange(before.Lines, _log.Count - before.Lines);
        Now = before.Now;
    }

    private void Reply(string mine, VestaSaid next)
    {
        _past.Push((Now, _log.Count));
        _log.Add(new(true, mine));
        Now = Say(next);
    }

    private VestaSaid Say(VestaSaid said)
    {
        _log.Add(new(false, said.Line));
        return said;
    }

    /// <summary>How long Vesta seems to write, in milliseconds: a little longer for more words, and never long.</summary>
    public int Pause => Math.Min(1500, 600 + Now.Line.Length * 7);
}

/// <summary>The words around a chat with Vesta. Her own lines stay on the server, so only people who have her ever receive them.</summary>
public static class VestaText
{
    public const string Name = "Vesta";
    public const string Portrait = "Vesta, a weathered stone bust of the goddess, with a little moss";
    public const string Open = "Talk with Vesta";
    public const string Again = "The fire's still going, if you'd like to talk again.";
    public const string Ask = "What sounds good?";
    public const string Example = "Any food at all";
    public const string Send = "Tell Vesta";
    public const string Never = "Never mind";
    public const string Privacy = "Vesta's lines are written ahead of time. Salus doesn't keep what you say to her.";
    public const string Undo = "Undo reply";
    public const string Over = "Start over";
    public const string Leave = "Back to my day";
    public const string Writing = "Vesta is writing";
    public const string Lost = "Vesta couldn't hear that. Check your connection and try again.";

    public static string Of(VestaTime time) => time switch
    {
        VestaTime.Morning => "This morning",
        VestaTime.Afternoon => "This afternoon",
        VestaTime.Dinner => "Around dinner",
        _ => "After dinner"
    };

    /// <summary>An hour in the light that suits the chat, for <see cref="Of(VestaTime)"/>'s part of the day.</summary>
    public static double Light(VestaTime time) => time switch { VestaTime.Morning => 7, VestaTime.Afternoon => 14, VestaTime.Dinner => 18, _ => 22 };
}
