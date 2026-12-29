using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The dashboard writes' limits ("Provider"), provisional (DEC-054 items 2 and 6, security review ST-053 S-6; OD-07):
/// a later owner answer changes configuration, not code. Checked when the host starts.
/// </summary>
public sealed class ProviderDashboardOptions
{
    public const string Section = "Provider";

    /// <summary>API-40.10: 3 intervals a day × 7 days × 3 kinds.</summary>
    public HoursLimits Hours { get; set; } = new();

    /// <summary>API-40.11.</summary>
    public SpecialHoursLimits SpecialHours { get; set; } = new();

    /// <summary>API-40.12.</summary>
    public LiveStatusLimits LiveStatus { get; set; } = new();

    /// <summary>API-40.15.</summary>
    public OperationalStatusLimits OperationalStatus { get; set; } = new();

    /// <summary>The phone's offline live-status queue (ST-054 design §9.3, DEC-060 item 4).</summary>
    public LiveStatusQueueLimits LiveStatusQueue { get; set; } = new();

    public static ProviderDashboardOptions From(IConfiguration configuration)
    {
        var options = new ProviderDashboardOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    /// <summary>Fails at startup, not on an owner's request, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (Hours.MaxIntervalsPerBranch <= 0)
            throw Invalid("Hours:MaxIntervalsPerBranch must be greater than 0.");
        if (SpecialHours.MaxFutureRows <= 0 || SpecialHours.MaxDaysAhead <= 0)
            throw Invalid("SpecialHours:MaxFutureRows and SpecialHours:MaxDaysAhead must be greater than 0.");
        if (OperationalStatus.ChangesPerDay <= 0)
            throw Invalid("OperationalStatus:ChangesPerDay must be greater than 0.");
        LiveStatus.EnsureValid();
        if (LiveStatusQueue.AskAfterMinutes <= 0 || LiveStatusQueue.AskAfterMinutes > LiveStatus.MaxHours * 60)
            throw Invalid("LiveStatusQueue:AskAfterMinutes must be between 1 and LiveStatus:MaxHours in minutes.");
    }

    private static InvalidOperationException Invalid(string message) => new($"{Section}:{message}");

    public sealed class HoursLimits
    {
        /// <summary>Security S-6: refused before any work.</summary>
        public int MaxIntervalsPerBranch { get; set; } = 63;
    }

    public sealed class SpecialHoursLimits
    {
        /// <summary>DEC-054 item 6: rows of a branch that end today or later.</summary>
        public int MaxFutureRows { get; set; } = 60;

        /// <summary>API-40.11: <c>dateTo</c> at most this many days after today (IST).</summary>
        public int MaxDaysAhead { get; set; } = 365;
    }

    public sealed class OperationalStatusLimits
    {
        /// <summary>DEC-054 item 6: changes a business may make in any 24 hours.</summary>
        public int ChangesPerDay { get; set; } = 10;
    }

    public sealed class LiveStatusQueueLimits
    {
        /// <summary>
        /// DEC-060 item 4, security S-1: a change the phone queued offline longer ago than this asks "Send now?"
        /// instead of being sent by itself. The phone reads it from API-40.12's options.
        /// </summary>
        public int AskAfterMinutes { get; set; } = 15;
    }
}

/// <summary>API-40.12's choices (DEC-072 item 1, 01 §4.7).</summary>
public sealed class LiveStatusLimits
{
    /// <summary>The schema's outer bound (<c>ck_live_exp</c>, 0032): no setting may pass it.</summary>
    public const int SchemaMaxHours = 24;

    private static readonly int[] DefaultDurationsHours = [1, 2, 4, 8, 12, 24];

    private const int PreferredDefaultHours = 4;

    /// <summary>
    /// The durations a provider may choose. The binder adds configured items to a list's existing ones, so the
    /// property starts empty and the defaults apply only when nothing is configured. The shipped settings name none:
    /// a deployment's own list, merged into theirs item by item, would keep the rest of it.
    /// </summary>
    public List<int> DurationsHours { get; set; } = [];

    /// <summary>01 §4.7: no status lasts longer, "until closing" included.</summary>
    public int MaxHours { get; set; } = SchemaMaxHours;

    /// <summary>
    /// The duration a client preselects. Unset, it follows the durations: 4 h when they offer it (DEC-072),
    /// else the first (<see cref="DefaultDuration"/>), so changing the list alone never fails the start.
    /// </summary>
    public int? DefaultHours { get; set; }

    /// <summary>
    /// The preselected duration: <see cref="DefaultHours"/>, or 4 h when offered, or the first duration.
    /// </summary>
    public int DefaultDuration => DefaultHours ?? (Durations.Contains(PreferredDefaultHours) ? PreferredDefaultHours
        : Durations[0]);

    /// <summary>Security S-6: sets and clears a branch may make in one hour.</summary>
    public int WritesPerHour { get; set; } = 30;

    /// <summary>The configured durations, or the defaults when none are configured.</summary>
    public IReadOnlyList<int> Durations => DurationsHours.Count > 0 ? DurationsHours : DefaultDurationsHours;

    public void EnsureValid()
    {
        if (MaxHours <= 0 || MaxHours > SchemaMaxHours)
            throw new InvalidOperationException(
                $"{ProviderDashboardOptions.Section}:LiveStatus:MaxHours must be between 1 and {SchemaMaxHours}.");
        if (Durations.Any(hours => hours <= 0 || hours > MaxHours))
            throw new InvalidOperationException(
                $"{ProviderDashboardOptions.Section}:LiveStatus:DurationsHours must each be between 1 and MaxHours.");
        if (!Durations.Contains(DefaultDuration))
            throw new InvalidOperationException(
                $"{ProviderDashboardOptions.Section}:LiveStatus:DefaultHours must be one of DurationsHours.");
        if (WritesPerHour <= 0)
            throw new InvalidOperationException(
                $"{ProviderDashboardOptions.Section}:LiveStatus:WritesPerHour must be greater than 0.");
    }
}
