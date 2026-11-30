using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

internal enum ScreenTimeoutDayType { Workday, Holiday }

internal sealed class ScreenTimeoutWindow
{
    public int StartMinute, EndMinute;
    public ScreenTimeoutDayType DayType;
    public DayOfWeek Weekday;
    internal int Slot { get { return ScreenTimeoutSchedule.Slot(DayType, Weekday); } }
}

internal sealed class LegacyScreenTimeoutWindow
{
    public int StartMinute, EndMinute, Day;
}

internal sealed class ScreenTimeoutSchedule
{
    internal const int InitialDefaultMinutes = 5, InitialSpecialMinutes = 120;
    internal const int MaxTimeoutMinutes = (int)(uint.MaxValue / 60);
    internal const int DaysPerWeek = 7, SlotCount = 2 * DaysPerWeek;
    const int FirstYear = 2026, LastYear = 2027;
    static readonly int[] NoWindows = new int[0];
    readonly int[][] dayWindows;
    readonly bool hasWindows;
    readonly uint defaultSeconds, specialSeconds;

    internal ScreenTimeoutSchedule(ScreenTimeoutWindow[] windows,
        int defaultMinutes = InitialDefaultMinutes, int specialMinutes = InitialSpecialMinutes)
    {
        dayWindows = Enumerable.Range(0, SlotCount)
            .Select(slot => MakeBoundaries(windows.Where(window => window.Slot == slot))).ToArray();
        hasWindows = windows.Length > 0;
        defaultSeconds = (uint)defaultMinutes * 60;
        specialSeconds = (uint)specialMinutes * 60;
    }

    internal static ScreenTimeoutWindow[] Defaults()
    {
        return Migrate(new[] {
            new LegacyScreenTimeoutWindow { Day = 0, StartMinute = 11 * 60, EndMinute = 12 * 60 },
            new LegacyScreenTimeoutWindow { Day = 0, StartMinute = 14 * 60, EndMinute = 18 * 60 },
            new LegacyScreenTimeoutWindow { Day = 0, StartMinute = 20 * 60, EndMinute = 23 * 60 },
            new LegacyScreenTimeoutWindow { Day = 1, StartMinute = 11 * 60, EndMinute = 12 * 60 },
            new LegacyScreenTimeoutWindow { Day = 1, StartMinute = 14 * 60, EndMinute = 18 * 60 }
        });
    }

    internal static int Slot(ScreenTimeoutDayType type, DayOfWeek day) { return (int)type * DaysPerWeek + (int)day; }

    internal static ScreenTimeoutWindow[] Migrate(LegacyScreenTimeoutWindow[] legacy)
    {
        if (legacy == null) return null;
        var weekly = new List<ScreenTimeoutWindow>();
        foreach (var window in legacy) {
            // Legacy groups: 0 = regular Sunday through Thursday and make-up Saturday, 1 = Friday, 2 = holiday.
            if (window == null || window.Day < 0 || window.Day > 2) return null;
            var type = window.Day == 2 ? ScreenTimeoutDayType.Holiday : ScreenTimeoutDayType.Workday;
            for (int day = 0; day < DaysPerWeek; day++) {
                if (type == ScreenTimeoutDayType.Workday && ((DayOfWeek)day == DayOfWeek.Friday) != (window.Day == 1)) continue;
                weekly.Add(new ScreenTimeoutWindow { DayType = type, Weekday = (DayOfWeek)day,
                    StartMinute = window.StartMinute, EndMinute = window.EndMinute });
            }
        }
        return weekly.OrderBy(window => window.Slot).ThenBy(window => window.StartMinute).ToArray();
    }

    internal static bool TryNormalize(ScreenTimeoutWindow[] windows, out ScreenTimeoutWindow[] ordered, out string error)
    {
        ordered = null;
        error = null;
        if (windows == null) return false;
        for (int i = 0; i < windows.Length; i++) {
            var window = windows[i];
            if (window == null || window.DayType < ScreenTimeoutDayType.Workday || window.DayType > ScreenTimeoutDayType.Holiday ||
                window.Weekday < DayOfWeek.Sunday || window.Weekday > DayOfWeek.Saturday) return false;
            if (window.StartMinute < 0 || window.EndMinute > 24 * 60 || window.StartMinute >= window.EndMinute) {
                error = "第 " + (i + 1) + " 行的结束时间必须晚于开始时间。";
                return false;
            }
        }
        var sorted = windows.OrderBy(window => window.Slot).ThenBy(window => window.StartMinute).ToArray();
        for (int i = 1; i < sorted.Length; i++) {
            if (sorted[i].Slot != sorted[i - 1].Slot || sorted[i].StartMinute >= sorted[i - 1].EndMinute) continue;
            error = "时段有重叠，请调整后保存。";
            return false;
        }
        ordered = sorted;
        return true;
    }

    static int[] MakeBoundaries(IEnumerable<ScreenTimeoutWindow> windows)
    {
        var boundaries = new List<int>();
        foreach (var window in windows) {
            int count = boundaries.Count;
            if (count > 0 && boundaries[count - 1] == window.StartMinute) {
                boundaries[count - 1] = window.EndMinute;
            } else {
                boundaries.Add(window.StartMinute);
                boundaries.Add(window.EndMinute);
            }
        }
        return boundaries.ToArray();
    }

    // General Office of the State Council, 国办发明电〔2025〕7号 and〔2026〕10号.
    // See README for the source of the inclusive holiday ranges and make-up dates.
    static readonly Tuple<DateTime, DateTime>[] Holidays = {
        Range(2026, 1, 1, 3), Range(2026, 2, 15, 23), Range(2026, 4, 4, 6),
        Range(2026, 5, 1, 5), Range(2026, 6, 19, 21), Range(2026, 9, 25, 27), Range(2026, 10, 1, 7),
        Range(2027, 1, 1, 3), Range(2027, 2, 5, 13), Range(2027, 4, 3, 5),
        Range(2027, 5, 1, 5), Range(2027, 6, 9, 9), Range(2027, 9, 15, 15), Range(2027, 10, 1, 7)
    };
    static readonly HashSet<DateTime> MakeupWorkdays = new HashSet<DateTime> {
        new DateTime(2026, 1, 4), new DateTime(2026, 2, 14), new DateTime(2026, 2, 28),
        new DateTime(2026, 5, 9), new DateTime(2026, 9, 20), new DateTime(2026, 10, 10),
        new DateTime(2027, 1, 31), new DateTime(2027, 2, 14), new DateTime(2027, 5, 8),
        new DateTime(2027, 9, 26), new DateTime(2027, 10, 9)
    };

    static Tuple<DateTime, DateTime> Range(int year, int month, int first, int last)
    {
        return Tuple.Create(new DateTime(year, month, first), new DateTime(year, month, last));
    }

    internal static DateTime BeijingTime(DateTimeOffset time) { return time.ToOffset(TimeSpan.FromHours(8)).DateTime; }
    internal static bool HasCalendar(int year) { return year >= FirstYear && year <= LastYear; }

    int[] Boundaries(DateTime day)
    {
        if (!HasCalendar(day.Year)) return NoWindows;
        foreach (var holiday in Holidays)
            if (day >= holiday.Item1 && day <= holiday.Item2) return dayWindows[Slot(ScreenTimeoutDayType.Holiday, day.DayOfWeek)];
        var type = day.DayOfWeek == DayOfWeek.Saturday && !MakeupWorkdays.Contains(day)
            ? ScreenTimeoutDayType.Holiday : ScreenTimeoutDayType.Workday;
        return dayWindows[Slot(type, day.DayOfWeek)];
    }

    internal uint Evaluate(DateTime time, out DateTime? nextChange)
    {
        nextChange = null;
        if (!HasCalendar(time.Year) || !hasWindows || defaultSeconds == specialSeconds) return defaultSeconds;

        DateTime day = time.Date;
        int[] boundaries = Boundaries(day);
        for (int i = 0; i < boundaries.Length; i++) {
            DateTime boundary = day.AddMinutes(boundaries[i]);
            if (boundary <= time) continue;
            if (i % 2 == 0) {
                nextChange = boundary;
                return defaultSeconds;
            }
            // Adjacent windows on consecutive eligible days keep the same timeout.
            while (boundary.TimeOfDay == TimeSpan.Zero) {
                boundaries = Boundaries(boundary);
                if (boundaries.Length == 0 || boundaries[0] != 0) break;
                boundary = boundary.AddMinutes(boundaries[1]);
            }
            nextChange = boundary;
            return specialSeconds;
        }

        for (day = day.AddDays(1); HasCalendar(day.Year); day = day.AddDays(1)) {
            boundaries = Boundaries(day);
            if (boundaries.Length == 0) continue;
            nextChange = day.AddMinutes(boundaries[0]);
            break;
        }
        return defaultSeconds;
    }
}

internal sealed class ScreenTimeoutScheduler
{
    readonly Action<uint> apply;
    readonly Stopwatch clock = Stopwatch.StartNew();
    ScreenTimeoutSchedule schedule;
    uint? lastTarget;
    long nextCheck;
    string error;

    internal ScreenTimeoutScheduler(Action<uint> apply, ScreenTimeoutWindow[] windows = null,
        int defaultMinutes = ScreenTimeoutSchedule.InitialDefaultMinutes,
        int specialMinutes = ScreenTimeoutSchedule.InitialSpecialMinutes)
    {
        this.apply = apply;
        Configure(windows ?? ScreenTimeoutSchedule.Defaults(), defaultMinutes, specialMinutes);
    }

    internal void Configure(ScreenTimeoutWindow[] windows, int defaultMinutes, int specialMinutes)
    {
        schedule = new ScreenTimeoutSchedule(windows, defaultMinutes, specialMinutes);
    }

    internal string Refresh(bool enabled, DateTime time, bool force)
    {
        if (!enabled) {
            lastTarget = null;
            error = null;
            return "已关闭 · Windows 保留当前关屏超时";
        }

        DateTime? next;
        uint seconds = schedule.Evaluate(time, out next);
        if (force || seconds != lastTarget || clock.ElapsedMilliseconds >= nextCheck) {
            lastTarget = seconds;
            nextCheck = clock.ElapsedMilliseconds + 30000;
            error = null;
            try { apply(seconds); }
            catch (Win32Exception ex) { error = "Windows 错误 " + ex.NativeErrorCode; }
            catch (InvalidOperationException ex) { error = ex.Message; }
        }
        if (error != null) return "应用失败 · " + error + " · 稍后重试";
        string current = "当前 " + FormatDuration(seconds);
        if (!ScreenTimeoutSchedule.HasCalendar(time.Year)) return current + " · 缺少 " + time.Year + " 年节假日日历";
        return current + (next.HasValue ? " · 下次切换 " + next.Value.ToString("MM/dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) : " · 日历内暂无后续切换");
    }

    static string FormatDuration(uint seconds)
    {
        if (seconds == 0) return "从不关屏";
        uint minutes = seconds / 60;
        uint hours = minutes / 60;
        if (hours == 0) return minutes + " 分钟";
        uint remainder = minutes % 60;
        return hours + " 小时" + (remainder == 0 ? "" : " " + remainder + " 分钟");
    }
}

internal sealed class AcScreenTimeout
{
    static readonly Guid Display = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");
    static readonly Guid VideoIdle = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
    Guid? pendingActivation;

    internal void Apply(uint seconds)
    {
        Guid scheme = ActiveScheme();
        if (Read(scheme) != seconds) {
            Guid subgroup = Display, setting = VideoIdle;
            Check(PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, seconds));
            pendingActivation = scheme;
        }
        if (pendingActivation == scheme) {
            if (ActiveScheme() != scheme) throw new InvalidOperationException("电源计划刚刚切换");
            Check(PowerSetActiveScheme(IntPtr.Zero, ref scheme));
            pendingActivation = null;
        }
        if (ActiveScheme() != scheme) throw new InvalidOperationException("电源计划刚刚切换");
        if (Read(scheme) != seconds) throw new InvalidOperationException("关屏超时读回不一致");
    }

    internal static Guid ActiveScheme()
    {
        IntPtr pointer;
        Check(PowerGetActiveScheme(IntPtr.Zero, out pointer));
        try { return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid)); }
        finally { LocalFree(pointer); }
    }

    internal static uint Read(Guid scheme)
    {
        Guid subgroup = Display, setting = VideoIdle;
        uint value;
        Check(PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out value));
        return value;
    }

    static void Check(uint result) { if (result != 0) throw new Win32Exception((int)result); }

    [DllImport("powrprof.dll")]
    static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")]
    static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")]
    static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
}
