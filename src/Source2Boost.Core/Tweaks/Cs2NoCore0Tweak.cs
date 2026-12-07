namespace Source2Boost.Core;

/// <summary>
/// Экспериментальный твик аффинити CS2: исключает логический процессор 0 из маски игры.
/// Использует общий расчёт маски с Cs2AffinityTweak, чтобы оба переключателя не перетирали
/// настройки друг друга. Полностью обратим: при отключении возвращает прежнюю маску топологии
/// либо все логические процессоры, если топологический твик не включён.
/// </summary>
public sealed class Cs2NoCore0Tweak : ITweak
{
    public const string StateKey = "cs2-no-core0";

    public string Id => StateKey;
    public TweakCategory Category => TweakCategory.CpuPower;
    public RiskLevel Risk => RiskLevel.Medium;
    public bool RequiresRestart => false;

    public L10n Title { get; } = new(
        "Убрать CS2 с ядра 0",
        "Прибрати CS2 з ядра 0",
        "Keep CS2 off CPU 0");

    public L10n Description { get; } = new(
        "Исключает логический процессор 0 из маски CS2. На некоторых системах это может уменьшить конкуренцию с системными прерываниями, но универсального прироста нет — сравнивай замеры. Настройка автоматически переприменяется, пока CS2 запущена.",
        "Виключає логічний процесор 0 з маски CS2. На деяких системах це може зменшити конкуренцію із системними перериваннями, але універсального приросту немає — порівнюй вимірювання.",
        "Excludes logical processor 0 from CS2's affinity mask. This may reduce contention with system interrupts on some PCs, but there is no universal gain—compare benchmarks. The setting is reapplied while CS2 is running.");

    public L10n Impact { get; } = new(
        "Возможное снижение статтеров",
        "Можливе зменшення статтерів",
        "Potentially fewer stutters");

    public bool IsSupported(TweakContext ctx) => Environment.ProcessorCount > 1;

    public bool IsApplied(TweakContext ctx) => ctx.Backup.LoadState(StateKey) == "1";

    public TweakResult Apply(TweakContext ctx)
    {
        try
        {
            ctx.Backup.SaveState(StateKey, "1");
            bool topology = ctx.Backup.LoadState(Cs2AffinityTweak.StateKey) == "1";
            ulong mask = Cs2Affinity.DesiredMask(ctx.Hardware, topology, noCore0: true);
            int count = Cs2Affinity.Apply(mask);
            ctx.Trace($"{Id}: enabled, applied to {count} running cs2 proc(s), mask=0x{mask:X}");
            return TweakResult.Ok();
        }
        catch (Exception ex) { return TweakResult.Fail(ex.Message); }
    }

    public TweakResult Revert(TweakContext ctx)
    {
        try
        {
            ctx.Backup.SaveState(StateKey, "0");
            bool topology = ctx.Backup.LoadState(Cs2AffinityTweak.StateKey) == "1";
            if (topology)
            {
                ulong mask = Cs2Affinity.DesiredMask(ctx.Hardware, topology: true, noCore0: false);
                Cs2Affinity.Apply(mask);
            }
            else
            {
                Cs2Affinity.Reset();
            }
            ctx.Trace($"{Id}: disabled, previous CS2 affinity restored");
            return TweakResult.Ok();
        }
        catch (Exception ex) { return TweakResult.Fail(ex.Message); }
    }
}
