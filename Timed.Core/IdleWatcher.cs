namespace Timed.Core;

/// <summary>
/// Spots when the user has been away. Works from when they were last active rather than how long they've been idle
/// now, so it also catches a laptop that slept and was woken with a key press.
/// </summary>
public class IdleWatcher
{
    private DateTime? lastActive;

    /// <summary>When this spell at the PC began, ignoring anything shorter than the threshold.</summary>
    public DateTime? ActiveSince { get; private set; }

    /// <summary>When they left, or null if they haven't been away.</summary>
    public DateTime? AwayFrom { get; private set; }

    /// <summary>When they came back, or null if they're still away.</summary>
    public DateTime? BackAt { get; private set; }

    public void Update(DateTime now, TimeSpan idle, TimeSpan threshold)
    {
        DateTime active = now - idle;
        if (lastActive == null || active - lastActive >= threshold)
        {
            ActiveSince = active;
        }
        if (AwayFrom == null)
        {
            if (idle >= threshold)
            {
                AwayFrom = active;
            }
            else if (active - lastActive >= threshold)
            {
                AwayFrom = lastActive;
            }
        }
        if (AwayFrom != null)
        {
            // Ignoring the question and leaving again makes it one longer absence.
            BackAt = idle < threshold ? BackAt ?? active : null;
        }
        lastActive = active;
    }

    public void Clear() => (AwayFrom, BackAt) = (null, null);
}
