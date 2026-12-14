using System.Windows;
using System.Windows.Media;
using Source2Boost.Core;

namespace Source2Boost.App.ViewModels;

/// <summary>Чип риска (текст + полупрозрачная заливка + ключ цвета текста) — общий для
/// списков «Твики» и «Откат», чтобы одинаковый вид не дублировался в двух местах.</summary>
public static class RiskChip
{
    public static (string Text, Brush Background, string ForegroundKey) For(RiskLevel risk)
        => (risk switch
        {
            RiskLevel.Safe => Loc.T("risk.safe"),
            RiskLevel.Medium => Loc.T("risk.medium"),
            RiskLevel.High => Loc.T("risk.high"),
            _ => Loc.T("risk.extreme"),
        }, ThemeAccentSoft(), "Accent");

    public static (string Text, Brush Background, string ForegroundKey) Soon()
        => (Loc.T("risk.soon"), ThemeAccentSoft(), "Accent");

    public static (string Text, Brush Background, string ForegroundKey) Experimental()
        => (Loc.T("risk.experimental"), ThemeAccentSoft(), "Accent");

    private static Brush ThemeAccentSoft()
    {
        // Palette resources are declared in MainWindow.Resources, not Application.Resources.
        // Resolve from the live main window so each chip uses the currently selected theme.
        if (Application.Current?.MainWindow?.TryFindResource("AccentSoft") is Brush themed)
            return themed;

        var fallback = new SolidColorBrush(Color.FromArgb(51, 67, 189, 245));
        fallback.Freeze();
        return fallback;
    }
}
