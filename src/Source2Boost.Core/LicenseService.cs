namespace Source2Boost.Core;

/// <summary>
/// Edition-aware feature access. PRO is a separate build flavor; STANDARD keeps
/// the original activation behavior and does not receive a simulated license.
/// </summary>
public enum Tier { Standard, Pro }

public static class LicenseService
{
#if DEBUG && !PRO_BUILD
    public static Tier DebugOverride { get; set; } = Tier.Standard;
#endif

    public static bool IsPro
    {
        get
        {
#if PRO_BUILD
            return true;
#elif DEBUG
            return DebugOverride == Tier.Pro;
#else
            return false;
#endif
        }
    }

    public static bool IsActivated
    {
        get
        {
#if PRO_BUILD
            return true;
#else
            return false;
#endif
        }
    }

    public static bool TrialActive => false;
    public static int TrialDaysLeft => 0;

    // PRO build is unlocked by its build flavor, not by a fake promo code.
    public static bool TryActivate(string? promoCode) => false;
}