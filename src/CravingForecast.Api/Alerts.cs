using System.Net;
using System.Text;
using Npgsql;

namespace CravingForecast.Api;

/// <summary>One kind of error, and how often it came since the last alert.</summary>
public sealed record AlertItem(string Where, string What, string? Kind, string? At, int Times);

/// <summary>
/// Remembers what the server logs as an error, for <see cref="AlertSender"/> to email. It keeps the wording from the code and the
/// kind of exception, never the values filled in or the exception's own message, because those could hold something about a person.
/// </summary>
public sealed class AlertLog : ILoggerProvider
{
    private const int Most = 20; // different kinds in one email; more than that are only counted

    private readonly Lock _gate = new();
    private readonly Dictionary<(string, string, string?, string?), int> _seen = [];
    private int _others;

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <summary>Everything since the last call, most frequent first, and how many errors didn't fit.</summary>
    public (IReadOnlyList<AlertItem> Items, int Others) Take()
    {
        lock (_gate)
        {
            var items = _seen.OrderByDescending(x => x.Value).Select(x => new AlertItem(x.Key.Item1, x.Key.Item2, x.Key.Item3, x.Key.Item4, x.Value)).ToList();
            var others = _others;
            _seen.Clear();
            _others = 0;
            return (items, others);
        }
    }

    private void Add(string where, string what, Exception? e)
    {
        var key = (where, what, Kind(e), Line(e));
        lock (_gate)
        {
            if (_seen.TryGetValue(key, out var times)) _seen[key] = times + 1;
            else if (_seen.Count < Most) _seen[key] = 1;
            else _others++;
        }
    }

    /// <summary>"DbUpdateException, PostgresException 23505": the types from the outside in, with Postgres's own code for what went wrong.</summary>
    private static string? Kind(Exception? e)
    {
        List<string> names = [];
        for (; e is not null && names.Count < 4; e = e.InnerException)
            names.Add(e is PostgresException p ? $"{e.GetType().Name} {p.SqlState}" : e.GetType().Name);
        return names.Count == 0 ? null : string.Join(", ", names);
    }

    /// <summary>The innermost line of Salus's own code that the error passed through.</summary>
    private static string? Line(Exception? e)
    {
        string? line = null;
        for (; e is not null; e = e.InnerException)
            line = e.StackTrace?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains(nameof(CravingForecast))) ?? line;
        return line?.Split(" in ")[0];
    }

    public void Dispose() { }

    private sealed class Logger(AlertLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level is LogLevel.Error or LogLevel.Critical;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(level) || e is OperationCanceledException) return;
            // The text as it's written in the code, with {Names} where the values would go.
            var what = (state as IEnumerable<KeyValuePair<string, object?>>)?.FirstOrDefault(x => x.Key == "{OriginalFormat}").Value as string;
            log.Add(category, what ?? "An error without a description", e);
        }
    }
}

/// <summary>
/// Emails the owner when the server logs an error: within a minute of the first, then at most once an hour with everything since.
/// Alerts go to Alerts:To or, when that's empty, to the contact form's inbox. With neither, there are none.
/// It can't report the server being down; .github/workflows/uptime.yml does that from outside.
/// </summary>
public sealed class AlertSender(AlertLog errors, IEmailSender email, IConfiguration config, TimeProvider clock, ILogger<AlertSender> log) : BackgroundService
{
    public static readonly TimeSpan Quiet = TimeSpan.FromHours(1);

    private DateTimeOffset _next = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken)) await SendDueAsync(stoppingToken);
    }

    public async Task SendDueAsync(CancellationToken ct = default)
    {
        var to = config["Alerts:To"] is { Length: > 0 } own ? own : config["Contact:ForwardTo"];
        if (string.IsNullOrEmpty(to) || clock.GetUtcNow() < _next) return;
        var (items, others) = errors.Take();
        if (items.Count == 0) return;

        _next = clock.GetUtcNow() + Quiet;
        try { await email.SendAsync(Compose(to, items, others, clock.GetUtcNow()), ct); }
        // Only a warning: an error here would raise an alert about the alert.
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Couldn't send an error alert"); }
    }

    private static OutgoingEmail Compose(string to, IReadOnlyList<AlertItem> items, int others, DateTimeOffset at)
    {
        var text = new StringBuilder($"The Salus server ran into a problem. This is what it logged up to {at:yyyy-MM-dd HH:mm} UTC.\n");
        foreach (var x in items)
        {
            text.Append($"\n{x.What}\n  {(x.Times == 1 ? "Once" : $"{x.Times} times")}, in {x.Where}\n");
            if (x.Kind is not null) text.Append($"  {x.Kind}\n");
            if (x.At is not null) text.Append($"  {x.At}\n");
        }
        if (others > 0) text.Append($"\nAnd {others} more of other kinds.\n");
        text.Append("\nThe full details are in the server's log in Render. Any more errors come together in one email, an hour from now at the earliest.\n");
        var all = text.ToString();
        return new OutgoingEmail(to, "Salus ran into a problem", all,
            $"<pre style=\"font-family:ui-monospace,Menlo,Consolas,monospace;font-size:13px;line-height:1.5;white-space:pre-wrap;color:#1E2A24\">{WebUtility.HtmlEncode(all)}</pre>");
    }
}
