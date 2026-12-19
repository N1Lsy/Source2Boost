using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Source2Boost.Core;

namespace Source2Boost.App;

/// <summary>
/// «Игровой фокус» (Boost Mode): временно УСЫПЛЯЕТ известные фоновые приложения (браузеры,
/// мессенджеры, медиа), чтобы освободить ядра CPU и RAM под CS2, и чистит standby-память.
/// По выходу из режима — будит их обратно. На CPU-bound системе это заметно поднимает 1% low
/// и убирает статтер от фоновой активности (вкладки браузера, облачные синхронизации, апдейтеры).
/// Discord/голос/музыку НЕ трогаем — ими пользуются прямо в игре (см. список Suspendable ниже).
///
/// БЕЗОПАСНОСТЬ: усыпляем ТОЛЬКО процессы из белого списка (никогда систему/Steam/CS2/себя).
/// Приостановленные PID пишутся в файл, чтобы гарантированно разбудить их даже после
/// перезапуска/краша приложения (ResumeLeftovers при старте + авто-Restore на выходе).
/// </summary>
internal static class GameBoostService
{
    private const int PROCESS_SUSPEND_RESUME = 0x0800;

    /// <summary>Белый список фоновых приложений, которые безопасно усыплять на время игры
    /// (имена процессов без .exe, регистр не важен).
    /// НАМЕРЕННО НЕ включаем: голос/чат (Discord, Telegram, TeamSpeak и т.п. — ими активно
    /// пользуются В игре), стриминг (OBS), музыку/медиа-плееры, Steam/steamwebhelper (оверлей/друзья).
    /// Оставляем только реальных «фоновых пожирателей», которые не нужны во время матча:
    /// браузеры (тяжёлые вкладки), облачные синхронизации, лончеры-апдейтеры.</summary>
    private static readonly HashSet<string> Suspendable = new(StringComparer.OrdinalIgnoreCase)
    {
        // Браузеры (главный источник фоновой нагрузки от вкладок)
        "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "iexplore",
        "browser", // Yandex Browser
        // Облачные синхронизации
        "dropbox", "onedrive", "yandexdisk", "googledrivefs", "megasync",
        // Почта / лончеры-апдейтеры (не игровой процесс)
        "thunderbird", "epicgameslauncher", "battle.net", "riotclientux",
    };

    private sealed record SuspendedProcess(int Pid, string Name, long StartTimeUtcTicks);

    private static string StateFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Source2Boost", "boost-suspended.txt");

    /// <summary>Режим сейчас активен (есть усыплённые процессы)?</summary>
    public static bool IsBoosted => File.Exists(StateFile);

    /// <summary>Усыпить фоновые приложения + почистить standby. Возвращает (сколько усыплено, имена).</summary>
    public static (int count, string names) Boost()
    {
        var suspended = new List<SuspendedProcess>();
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        int self = Environment.ProcessId;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == self) continue;
                if (!Suspendable.Contains(p.ProcessName)) continue;
                if (SuspendProcess(p.Id))
                {
                    suspended.Add(new SuspendedProcess(p.Id, p.ProcessName, p.StartTime.ToUniversalTime().Ticks));
                    names.Add(p.ProcessName);
                }
            }
            catch { /* процесс мог исчезнуть/нет доступа — пропускаем */ }
            finally { p.Dispose(); }
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
            File.WriteAllText(StateFile, JsonSerializer.Serialize(suspended));
        }
        catch (Exception ex) { Logger.Error("boost: cannot write state", ex); }

        // Разово освобождаем standby-память (безусловно) — после усыпления фон отпустил её.
        try { StandbyMemoryCleaner.Run(force: true); } catch { }

        Logger.Info($"boost: suspended {suspended.Count} procs [{string.Join(",", names)}]");
        return (suspended.Count, string.Join(", ", names));
    }

    /// <summary>Разбудить всё, что усыпляли (по файлу состояния), и снять режим.</summary>
    public static int Restore()
    {
        int resumed = 0;
        try
        {
            if (!File.Exists(StateFile)) return 0;

            List<SuspendedProcess>? entries;
            try
            {
                entries = JsonSerializer.Deserialize<List<SuspendedProcess>>(File.ReadAllText(StateFile));
            }
            catch (JsonException)
            {
                // Старый PID-only формат небезопасен: PID мог быть переиспользован.
                // Не пытаемся вслепую возобновлять неизвестные процессы.
                Logger.Warn("boost: legacy PID-only state ignored; refusing unsafe resume");
                File.Delete(StateFile);
                return 0;
            }

            var pending = new List<SuspendedProcess>();
            foreach (var entry in entries ?? new())
            {
                try
                {
                    using var process = Process.GetProcessById(entry.Pid);
                    // Защита от PID reuse: сверяем имя и точное время запуска.
                    if (!string.Equals(process.ProcessName, entry.Name, StringComparison.OrdinalIgnoreCase) ||
                        process.StartTime.ToUniversalTime().Ticks != entry.StartTimeUtcTicks)
                        continue; // это уже другой процесс — не трогаем его

                    if (ResumeProcess(entry.Pid)) resumed++;
                    else pending.Add(entry); // не удалось разбудить — сохранить для следующей попытки
                }
                catch (ArgumentException)
                {
                    // Исходный процесс уже завершился — восстанавливать нечего.
                }
                catch (Exception ex)
                {
                    Logger.Warn($"boost: cannot verify/resume PID {entry.Pid}: {ex.Message}");
                    pending.Add(entry);
                }
            }

            if (pending.Count == 0) File.Delete(StateFile);
            else File.WriteAllText(StateFile, JsonSerializer.Serialize(pending));
        }
        catch (Exception ex) { Logger.Error("boost: restore failed", ex); }
        Logger.Info($"boost: resumed {resumed} procs");
        return resumed;
    }

    /// <summary>Подстраховка при старте приложения: если прошлый сеанс упал/закрылся в режиме
    /// Boost — будим оставшиеся усыплённые процессы, чтобы не оставить браузер «замороженным».</summary>
    public static void ResumeLeftovers()
    {
        if (IsBoosted)
        {
            var n = Restore();
            if (n > 0) Logger.Info($"boost: resumed {n} leftover procs on startup");
        }
    }

    private static bool SuspendProcess(int pid)
    {
        var h = OpenProcess(PROCESS_SUSPEND_RESUME, false, pid);
        if (h == IntPtr.Zero) return false;
        try { return NtSuspendProcess(h) == 0; }
        finally { CloseHandle(h); }
    }

    private static bool ResumeProcess(int pid)
    {
        var h = OpenProcess(PROCESS_SUSPEND_RESUME, false, pid);
        if (h == IntPtr.Zero) return false;
        try { return NtResumeProcess(h) == 0; }
        finally { CloseHandle(h); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);

    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr processHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
