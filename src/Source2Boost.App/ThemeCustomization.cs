using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace Source2Boost.App;

public partial class MainWindow
{
    private bool _themeUiReady;

    private sealed record ThemePalette(string Bg, string Side, string Surface, string Card, string Line, string Text, string Text2, string Muted, string Accent, string AccentSoft, string Good, string Warn, string Crit, bool Dark);

    private static readonly Dictionary<string, ThemePalette> ThemePalettes = new()
    {
        ["ocean"] = new("#0B1220","#0E192B","#122238","#172B43","#29415E","#F1F7FF","#B7C9DD","#91A8C0","#43BDF5","#3343BDF5","#48D6A0","#F2C66D","#FF7185",true),
        ["graphite"] = new("#D9DEE5","#CFD5DE","#E2E6EC","#E8EBF0","#B8C1CC","#202A36","#465465","#657487","#397DB8","#22397DB8","#247A57","#91620C","#B53F53",false),
        ["purple"] = new("#171126","#211832","#2A2040","#33264D","#51406D","#F5F0FF","#D0C3E8","#A99ABD","#B58BFF","#33B58BFF","#59D6A0","#E9C36B","#FF7D9B",true),
        ["emerald"] = new("#0D1916","#12231D","#193027","#203A30","#345A49","#EFFAF4","#BBD8C8","#8EAD9C","#48D69A","#3348D69A","#70E0A9","#E6C76E","#FF8190",true),
        ["crimson"] = new("#1B1116","#28171E","#351F29","#402631","#62404D","#FFF2F5","#E0C1CB","#B99AA5","#FF7185","#33FF7185","#65D6A0","#F0C36B","#FF8B9B",true),
        ["amber"] = new("#1D1810","#292216","#382E1C","#443720","#665638","#FFF8E8","#E4D5B4","#B8A47E","#E7B84F","#33E7B84F","#83D6A0","#F4CE73","#FF8790",true),
        ["rose"] = new("#1D121A","#2A1A26","#382335","#442B40","#68445F","#FFF2FA","#E3C5D9","#BE9FB5","#F28BC7","#33F28BC7","#75D9A5","#EAC46F","#FF8498",true)
    };

    private void InitializeThemeSelection()
    {
        string saved = Ctx().Backup.LoadState("ui-theme");
        string key = !string.IsNullOrWhiteSpace(saved) && (ThemePalettes.ContainsKey(saved) || saved == "custom") ? saved : "ocean";
        var items = CmbTheme.Items.Cast<ComboBoxItem>().ToList();
        CmbTheme.SelectedIndex = Math.Max(0, items.FindIndex(i => (string?)i.Tag == key));
        TxtThemeBg.Text = Ctx().Backup.LoadState("ui-custom-bg") is { Length: > 0 } bg ? bg : "#0B1220";
        TxtThemeCard.Text = Ctx().Backup.LoadState("ui-custom-card") is { Length: > 0 } card ? card : "#172B43";
        TxtThemeAccent.Text = Ctx().Backup.LoadState("ui-custom-accent") is { Length: > 0 } accent ? accent : "#43BDF5";
        _themeUiReady = true;
        if (key == "custom") ApplyCustomTheme(null, null); else ApplyTheme(key);
    }

    private void CmbTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_themeUiReady || CmbTheme.SelectedItem is not ComboBoxItem item || item.Tag is not string key) return;
        if (key == "custom") ApplyCustomTheme(null, null); else ApplyTheme(key);
    }

    private void ApplyTheme(string key)
    {
        if (!ThemePalettes.TryGetValue(key, out var p)) return;
        _dark = p.Dark;
        SetBrush("Bg",p.Bg); SetBrush("Side",p.Side); SetBrush("Surface",p.Surface); SetBrush("Card",p.Card); SetBrush("Line",p.Line);
        SetBrush("Text",p.Text); SetBrush("Text2",p.Text2); SetBrush("Muted",p.Muted); SetBrush("Accent",p.Accent); SetBrush("AccentSoft",p.AccentSoft);
        SetBrush("Good",p.Good); SetBrush("Warn",p.Warn); SetBrush("Crit",p.Crit);
        UpdateThemeDerivedBrushes(p.Accent, p.Bg, p.Good, p.Warn, p.Crit, p.Muted);
        ApplicationThemeManager.Apply(p.Dark ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light);
        ApplyAccent(); RecolorNav(); RefreshBoostHighlight();
        if (_themeUiReady) Ctx().Backup.SaveState("ui-theme", key);
    }

    private void ApplyCustomTheme_Click(object sender, RoutedEventArgs e) => ApplyCustomTheme(sender, e);

    private void ApplyCustomTheme(object? sender, RoutedEventArgs? e)
    {
        if (!TryHex(TxtThemeBg.Text, out string bg) || !TryHex(TxtThemeCard.Text, out string card) || !TryHex(TxtThemeAccent.Text, out string accent))
        { TxtThemeStatus.Text = "Укажи HEX в формате #RRGGBB"; TxtThemeStatus.Foreground = (Brush)FindResource("Crit"); return; }
        _dark = IsDarkColor(bg);
        string text = _dark ? "#F1F7FF" : "#202A36";
        string text2 = _dark ? "#B7C9DD" : "#465465";
        string muted = _dark ? "#91A8C0" : "#657487";
        SetBrush("Bg",bg); SetBrush("Side",Mix(bg,card,0.45)); SetBrush("Surface",Mix(bg,card,0.65)); SetBrush("Card",card); SetBrush("Line",Mix(card,accent,0.28));
        SetBrush("Text",text); SetBrush("Text2",text2); SetBrush("Muted",muted); SetBrush("Accent",accent); SetBrush("AccentSoft","#33"+accent.TrimStart('#'));
        string good = _dark ? "#48D6A0" : "#247A57";
        string warn = _dark ? "#F2C66D" : "#91620C";
        string crit = _dark ? "#FF7185" : "#B53F53";
        SetBrush("Good",good); SetBrush("Warn",warn); SetBrush("Crit",crit);
        UpdateThemeDerivedBrushes(accent, bg, good, warn, crit, muted);
        ApplicationThemeManager.Apply(_dark ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light); ApplyAccent(); RecolorNav(); RefreshBoostHighlight();
        if (_themeUiReady)
        {
            Ctx().Backup.SaveState("ui-theme","custom"); Ctx().Backup.SaveState("ui-custom-bg",bg); Ctx().Backup.SaveState("ui-custom-card",card); Ctx().Backup.SaveState("ui-custom-accent",accent);
            TxtThemeStatus.Text = "Тема применена"; TxtThemeStatus.Foreground = (Brush)FindResource("Good");
        }
    }


    private void UpdateThemeDerivedBrushes(string accent, string bg, string good, string warn, string crit, string muted)
    {
        SetBrush("GoodSoft", "#33" + good.TrimStart('#'));
        SetBrush("WarnSoft", "#33" + warn.TrimStart('#'));
        SetBrush("CritSoft", "#33" + crit.TrimStart('#'));
        SetBrush("MutedSoft", "#33" + muted.TrimStart('#'));

        var gradient = new LinearGradientBrush(Hex(accent), Hex(Mix(accent, bg, 0.30)), new Point(0, 0), new Point(1, 1));
        gradient.Freeze();
        Resources["AccentGrad"] = gradient;
        
        // Recreate list view models so their semantic chips use the newly selected palette.
        BuildTweaks();
        if (_activePanelId == "restore") BuildRestore();
    }

    private static bool IsDarkColor(string hex)
    {
        var color = Hex(hex);
        double luminance = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
        return luminance < 0.52;
    }

    private static bool TryHex(string value, out string normalized)
    {
        normalized = value.Trim(); if (!normalized.StartsWith("#")) normalized = "#" + normalized;
        if (normalized.Length != 7) return false;
        try { _ = Hex(normalized); return true; } catch { return false; }
    }

    private static string Mix(string a, string b, double amount)
    {
        var ca = Hex(a); var cb = Hex(b);
        byte m(byte x, byte y) => (byte)Math.Clamp((int)Math.Round(x * (1 - amount) + y * amount), 0, 255);
        return $"#{m(ca.R,cb.R):X2}{m(ca.G,cb.G):X2}{m(ca.B,cb.B):X2}";
    }
}