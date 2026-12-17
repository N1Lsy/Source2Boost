namespace Source2Boost.Core;

/// <summary>
/// Compatibility implementation for the source snapshot, which contains Pro UI references
/// but does not include the original licensing backend. This build remains STANDARD-only.
/// No activation, trial, network request, or paid-feature unlock is simulated.
/// </summary>
public enum Tier { Standard, Pro }

public static class LicenseService
{
#if DEBUG
    public static Tier DebugOverride { get; set; } = Tier.Standard;
#endif

    public static bool IsPro
    {
        get
        {
#if DEBUG
            return DebugOverride == Tier.Pro;
#else
            return false;
#endif
        }
    }

    public static bool IsActivated => false;
    public static bool TrialActive => false;
    public static int TrialDaysLeft => 0;

    public static bool TryActivate(string? promoCode) => false;
}
