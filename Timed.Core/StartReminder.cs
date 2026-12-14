using Timed.Core.Hours;

namespace Timed.Core;

/// <summary>Works out when to ask someone if they've forgotten to press Start.</summary>
public class StartReminder
{
    private static readonly TimeSpan AtTheKeyboard = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan AfterStarting = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AfterStopping = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan NewSpell = TimeSpan.FromMinutes(15);

    private readonly IdleWatcher presence = new();
    private DateTime quietUntil;

    /// <summary>Call this all the time, recording or not, so it knows when they sat down.</summary>
    public void Update(DateTime now, TimeSpan idle)
    {
        presence.Update(now, idle, NewSpell);
        presence.Clear();
    }

    public void StayQuietUntil(DateTime time) => quietUntil = time;

    /// <summary>
    /// When they seem to have started work, if it's time to ask. Null if not. Only asks in planned hours, after a few
    /// minutes of activity, and leaves them alone for a while after they press Stop.
    /// </summary>
    public DateTime? Check(DateTime now, TimeSpan idle, DaySummary today, DateTime? lastEnd)
    {
        if (now < quietUntil || idle > AtTheKeyboard || today.DayOff != null || now - lastEnd < AfterStopping
            || today.Sessions.FirstOrDefault(s => s.StartUtc <= now && now < s.EndUtc) is not { } session)
        {
            return null;
        }
        DateTime since = new[] { session.StartUtc, presence.ActiveSince ?? now, lastEnd ?? DateTime.MinValue }.Max();
        return now - since >= AfterStarting ? since : null;
    }
}
