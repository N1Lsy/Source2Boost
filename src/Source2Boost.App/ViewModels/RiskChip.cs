using System.Windows;
using System.Windows.Media;
using Source2Boost.Core;

namespace Source2Boost.App.ViewModels;

/// <summary>Чип риска (текст + полупрозрачная заливка + ключ цвета текста) — общий для
/// списков «Твики» и «Откат», чтобы одинаковый вид не дублировался в двух местах.</summary>
public static class RiskChip
{
    public static (string Text, Brush Background, string ForegroundKey) For(RiskLevel risk) => risk switch
    {
        RiskLevel.Safe   => (Loc.T("risk.safe"),    ThemeSoft("GoodSoft", 0x32, 0xCD, 0x32), "Good"),
        RiskLevel.Medium => (Loc.T("risk.medium"),  ThemeSoft("WarnSoft", 0xF5, 0xC5, 0x3D), "Warn"),
        RiskLevel.High   => (Loc.T("risk.high"),    ThemeSoft("CritSoft", 0xFF, 0x6B, 0x6F), "Crit"),
        _                => (Loc.T("risk.extreme"), ThemeSoft("CritSoft", 0xC0, 0x1F, 0x4A), "Crit"),
    };

    public static (string Text, Brush Background, string ForegroundKey) Soon()
        => (Loc.T("risk.soon"), ThemeSoft("MutedSoft", 0x8D, 0x80, 0x69), "Muted");

    /// <summary>Бейдж «эксперимент» (Лаборатория) — фиолетовый, отличается от риск-чипов.</summary>
    public static (string Text, Brush Background, string ForegroundKey) Experimental()
        => (Loc.T("risk.experimental"), ThemeSoft("AccentSoft", 0x9B, 0x6D, 0xFF), "Accent");

    private static Brush ThemeSoft(string resourceKey, byte r, byte g, byte b)
    {
        // Use the active theme's semantic color for each category chip.
        if (Application.Current?.TryFindResource(resourceKey) is Brush themed)
            return themed;

        var fallback = new SolidColorBrush(Color.FromArgb(51, r, g, b));
        fallback.Freeze();
        return fallback;
    }
}
