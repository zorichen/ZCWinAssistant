using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

internal static class ScreenTimeoutChecks
{
    const uint Short = 5 * 60;
    const uint Long = 120 * 60;

    internal static void Verify(Action<bool,string> check)
    {
        DateTime day = new DateTime(2026, 11, 26);
        var schedule = new ScreenTimeoutSchedule(ScreenTimeoutSchedule.Defaults());
        int[] hours = { 11, 12, 14, 18, 20, 23 };
        for (int i = 0; i < hours.Length; i++) {
            DateTime boundary = day.AddHours(hours[i]);
            DateTime? next;
            uint before = i % 2 == 0 ? Short : Long;
            uint after = before == Short ? Long : Short;
            check(schedule.Evaluate(boundary.AddTicks(-1), out next) == before && next == boundary, "Before " + boundary);
            check(schedule.Evaluate(boundary, out next) == after && next > boundary, "At " + boundary);
        }

        foreach (var row in Cases()) {
            DateTime? next;
            check(schedule.Evaluate(row.Item1, out next) == row.Item2, "Wrong timeout at " + row.Item1);
        }
        var migrated = ScreenTimeoutSchedule.Migrate(new[] {
            new LegacyScreenTimeoutWindow { Day = 0, StartMinute = 480, EndMinute = 540 },
            new LegacyScreenTimeoutWindow { Day = 1, StartMinute = 600, EndMinute = 660 },
            new LegacyScreenTimeoutWindow { Day = 2, StartMinute = 720, EndMinute = 780 }
        });
        check(migrated.Length == ScreenTimeoutSchedule.SlotCount && migrated.Select(rule => rule.Slot).Distinct().Count() == ScreenTimeoutSchedule.SlotCount, "Migrate one legacy range into each corresponding day.");
        check(migrated[0].StartMinute == 480 && migrated[5].StartMinute == 600 && migrated[6].StartMinute == 480 && migrated[13].StartMinute == 720, "Keep the legacy workday, Friday, make-up Saturday and holiday times.");

        var weeklySchedule = new ScreenTimeoutSchedule(IndependentWindows());
        foreach (var row in IndependentCases()) {
            DateTime? next;
            check(weeklySchedule.Evaluate(row.Item1, out next) == row.Item2, "Apply only the selected weekday and date type at " + row.Item1);
        }
        DateTime? transition;
        schedule.Evaluate(new DateTime(2026, 11, 27, 18, 0, 0), out transition);
        check(transition == new DateTime(2026, 11, 29, 11, 0, 0), "Skip Friday night and Saturday when predicting the next change.");
        schedule.Evaluate(new DateTime(2026, 10, 1, 11, 0, 0), out transition);
        check(transition == new DateTime(2026, 10, 8, 11, 0, 0), "Skip the full National Day holiday.");
        check(schedule.Evaluate(new DateTime(2028, 1, 1, 14, 0, 0), out transition) == Short && !transition.HasValue, "Unknown year uses five minutes.");
        check(ScreenTimeoutSchedule.BeijingTime(new DateTimeOffset(2026, 11, 28, 7, 0, 0, TimeSpan.FromHours(-8))) == new DateTime(2026, 11, 28, 23, 0, 0), "Use Beijing time regardless of Windows time zone.");

        schedule = new ScreenTimeoutSchedule(CustomWindows());
        var friday = new DateTime(2026, 11, 27);
        check(schedule.Evaluate(friday.AddHours(20).AddMinutes(29), out transition) == Short && transition == friday.AddHours(20).AddMinutes(30), "Show the edited minute boundary.");
        check(schedule.Evaluate(friday.AddHours(20).AddMinutes(30), out transition) == Long && transition == friday.AddHours(23), "The Friday window takes effect on Friday.");
        check(schedule.Evaluate(friday.AddHours(23), out transition) == Short, "Friday uses its own end time.");
        var sunday = new DateTime(2026, 11, 29);
        check(schedule.Evaluate(sunday.AddHours(23), out transition) == Long && transition == sunday.AddDays(1).AddMinutes(15), "Adjacent cross-midnight slots avoid a false change at midnight.");
        var holidayFriday = new DateTime(2026, 9, 25);
        check(schedule.Evaluate(holidayFriday.AddHours(15).AddMinutes(30), out transition) == Long && transition == holidayFriday.AddHours(16).AddMinutes(20), "An edited holiday window takes precedence over the Friday category.");
        check(schedule.Evaluate(holidayFriday.AddHours(20).AddMinutes(30), out transition) == Short, "A holiday Friday does not inherit the Friday slot.");
        check(new ScreenTimeoutSchedule(new ScreenTimeoutWindow[0]).Evaluate(sunday, out transition) == Short && !transition.HasValue, "An empty schedule always uses five minutes.");

        var custom = new ScreenTimeoutSchedule(CustomWindows(), 7, 95);
        DateTime customStart = friday.AddHours(20).AddMinutes(30);
        check(custom.Evaluate(customStart.AddMinutes(-1), out transition) == 420 && transition == customStart, "Apply the configured default until the window starts.");
        check(custom.Evaluate(customStart, out transition) == 5700 && transition == friday.AddHours(23), "Use the configured special duration inside the window.");
        check(custom.Evaluate(new DateTime(2028, 1, 1), out transition) == 420 && !transition.HasValue, "Fallback uses the configured default when the calendar runs out.");
        check(new ScreenTimeoutSchedule(CustomWindows(), 7, 7).Evaluate(customStart, out transition) == 420 && !transition.HasValue, "Identical durations have no scheduled change.");
        check(new ScreenTimeoutSchedule(CustomWindows(), 7, 0).Evaluate(customStart, out transition) == 0, "Zero means never turn off the screen.");

        var targets = new List<uint>();
        var scheduler = new ScreenTimeoutScheduler(targets.Add);
        scheduler.Refresh(false, day.AddHours(11), true);
        check(targets.Count == 0, "Disabled scheduling leaves the Windows value alone.");
        scheduler.Refresh(true, day.AddHours(11), true);
        scheduler.Refresh(true, day.AddHours(11).AddSeconds(1), false);
        scheduler.Refresh(true, day.AddHours(12), false);
        scheduler.Refresh(true, day.AddHours(12), true);
        check(targets.Count == 3 && targets[0] == Long && targets[1] == Short && targets[2] == Short, "Apply at enable, cutoff and forced resume.");
        targets.Clear();
        scheduler.Configure(CustomWindows(), 7, 0);
        string never = scheduler.Refresh(true, customStart, true);
        scheduler.Refresh(false, customStart, false);
        scheduler.Refresh(true, customStart, false);
        check(never.Contains("从不关屏") && targets.Count == 2 && targets[0] == 0 && targets[1] == 0, "Apply zero both initially and when re-enabled.");
        bool fail = true;
        scheduler = new ScreenTimeoutScheduler(delegate(uint value) { if (fail) throw new Win32Exception(5); });
        check(scheduler.Refresh(true, day, true).Contains("Windows 错误 5"), "Report a Windows write failure.");
        fail = false;
        check(scheduler.Refresh(true, day, true).Contains("当前 5 分钟"), "Clear the error after applying successfully.");
    }

    static IEnumerable<Tuple<DateTime,uint>> Cases()
    {
        yield return Tuple.Create(new DateTime(2026, 11, 27, 14, 0, 0), Long); // Working Friday afternoon.
        yield return Tuple.Create(new DateTime(2026, 11, 27, 20, 0, 0), Short); // Working Friday exception.
        yield return Tuple.Create(new DateTime(2026, 11, 29, 20, 0, 0), Long); // Ordinary Sunday.
        yield return Tuple.Create(new DateTime(2026, 11, 28, 14, 0, 0), Short); // Ordinary Saturday.
        yield return Tuple.Create(new DateTime(2026, 9, 27, 14, 0, 0), Short); // Sunday in Mid-Autumn holiday.
        yield return Tuple.Create(new DateTime(2026, 10, 10, 20, 0, 0), Long); // Make-up Saturday.
        yield return Tuple.Create(new DateTime(2026, 6, 19, 11, 0, 0), Short); // Friday public holiday.
        yield return Tuple.Create(new DateTime(2026, 9, 20, 14, 0, 0), Long); // Make-up Sunday.
        yield return Tuple.Create(new DateTime(2027, 1, 3, 14, 0, 0), Short); // Sunday in New Year holiday.
        yield return Tuple.Create(new DateTime(2027, 1, 31, 20, 0, 0), Long); // Make-up Sunday.
        yield return Tuple.Create(new DateTime(2027, 2, 5, 14, 0, 0), Short); // Spring Festival weekday.
        yield return Tuple.Create(new DateTime(2027, 5, 8, 20, 0, 0), Long); // Make-up Saturday.
        yield return Tuple.Create(new DateTime(2027, 6, 9, 14, 0, 0), Short); // Single-day holiday.
    }

    static ScreenTimeoutWindow[] CustomWindows()
    {
        return new[] {
            Window(ScreenTimeoutDayType.Workday, DayOfWeek.Sunday, 23 * 60, 24 * 60),
            Window(ScreenTimeoutDayType.Workday, DayOfWeek.Monday, 0, 15),
            Window(ScreenTimeoutDayType.Workday, DayOfWeek.Friday, 20 * 60 + 30, 23 * 60),
            Window(ScreenTimeoutDayType.Workday, DayOfWeek.Saturday, 23 * 60, 24 * 60),
            Window(ScreenTimeoutDayType.Holiday, DayOfWeek.Friday, 15 * 60 + 30, 16 * 60 + 20)
        };
    }

    static ScreenTimeoutWindow Window(ScreenTimeoutDayType type, DayOfWeek weekday, int start, int end)
    {
        return new ScreenTimeoutWindow { DayType = type, Weekday = weekday, StartMinute = start, EndMinute = end };
    }

    static ScreenTimeoutWindow[] IndependentWindows()
    {
        return Enumerable.Range(0, ScreenTimeoutSchedule.SlotCount).Select(slot =>
            Window((ScreenTimeoutDayType)(slot / 7), (DayOfWeek)(slot % 7), 480 + 5 * slot, 482 + 5 * slot)).ToArray();
    }

    static IEnumerable<Tuple<DateTime,uint>> IndependentCases()
    {
        DateTime workSunday = new DateTime(2026, 9, 20);
        DateTime workMonday = new DateTime(2026, 11, 30);
        DateTime holidayStart = new DateTime(2026, 10, 1);
        for (int weekday = 0; weekday < 7; weekday++) {
            DateTime workday = weekday == 0 ? workSunday : weekday == 6 ? new DateTime(2026, 10, 10) : workMonday.AddDays(weekday - 1);
            DateTime holiday = holidayStart.AddDays((weekday - (int)holidayStart.DayOfWeek + 7) % 7);
            DateTime workTime = workday.AddMinutes(480 + 5 * weekday);
            DateTime holidayTime = holiday.AddMinutes(480 + 5 * (7 + weekday));
            yield return Tuple.Create(workTime.AddMinutes(35), Short);
            yield return Tuple.Create(workTime, Long);
            yield return Tuple.Create(holidayTime.AddMinutes(-35), Short);
            yield return Tuple.Create(holidayTime, Long);
        }
        var ordinarySaturday = new DateTime(2026, 11, 28, 9, 5, 0);
        yield return Tuple.Create(ordinarySaturday, Long); // A regular Saturday can have an independent weekend schedule.
        yield return Tuple.Create(ordinarySaturday.AddMinutes(-35), Short);
    }

    internal static void VerifySettingsUi(Action<bool,string> check)
    {
        string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screen-timeout-ui-check");
        Directory.CreateDirectory(folder);
        string config = Path.Combine(folder, "settings.json");
        File.WriteAllText(config, "{\"WidgetVisible\":false,\"LeftOffset\":17,\"ScreenTimeoutWindows\":[" +
            "{\"Day\":0,\"StartMinute\":660,\"EndMinute\":720},{\"Day\":0,\"StartMinute\":840,\"EndMinute\":1080}," +
            "{\"Day\":0,\"StartMinute\":1200,\"EndMinute\":1380},{\"Day\":1,\"StartMinute\":660,\"EndMinute\":720}," +
            "{\"Day\":1,\"StartMinute\":840,\"EndMinute\":1080}]}");
        RuntimeHelpers.RunClassConstructor(typeof(Settings).TypeHandle);
        FieldInfo filePath = typeof(Settings).GetField("FilePath");
        string originalPath = Settings.FilePath;
        string originalInput = Environment.GetEnvironmentVariable("ENGLISH_INPUT_LOCK_DATA");
        try {
            filePath.SetValue(null, config);
            check(Settings.FilePath == config, "Use the isolated test configuration.");
            Environment.SetEnvironmentVariable("ENGLISH_INPUT_LOCK_DATA", Path.Combine(folder, "input"));
            using (var sensors = new SensorService(1000, 5000))
            using (var form = new AssistantForm(sensors, Settings.Load())) {
                form.ShowMain(AssistantForm.GeneralPage);
                Application.DoEvents();
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var nav = (ActionButton[])typeof(AssistantForm).GetField("nav", flags).GetValue(form);
                var page = (ScreenTimeoutPanel)typeof(AssistantForm).GetField("screenTimeout", flags).GetValue(form);
                check(!page.Visible, "General settings no longer contains the screen timeout page.");
                nav[AssistantForm.ScreenTimeoutPage].PerformClick();
                Application.DoEvents();
                var toggle = (ToggleSwitch)typeof(ScreenTimeoutPanel).GetField("enabled", flags).GetValue(page);
                var status = (Label)typeof(ScreenTimeoutPanel).GetField("status", flags).GetValue(page);
                var feedback = (Label)typeof(ScreenTimeoutPanel).GetField("feedback", flags).GetValue(page);
                var week = (DataGridView)typeof(ScreenTimeoutPanel).GetField("week", flags).GetValue(page);
                var save = (ActionButton)typeof(ScreenTimeoutPanel).GetField("save", flags).GetValue(page);
                var defaultDuration = (TextBox)typeof(ScreenTimeoutPanel).GetField("defaultDuration", flags).GetValue(page);
                var specialDuration = (TextBox)typeof(ScreenTimeoutPanel).GetField("specialDuration", flags).GetValue(page);
                check(toggle.Visible && !toggle.Checked && nav[AssistantForm.ScreenTimeoutPage].Selected, "The switch defaults to off on its own page.");
                check(week.Rows.Count == 7 && week.Columns.Count == 3 && week.Columns[1].HeaderText == "工作日" && week.Columns[2].HeaderText == "节假日",
                    "Show all fourteen schedules in one table.");
                check(week[0, 0].Value.Equals("周日") && week[0, 6].Value.Equals("周六") && week[0, 6].ReadOnly &&
                    week[1, 0].Value.Equals("11:00–12:00, 14:00–18:00, 20:00–23:00") &&
                    week[1, 5].Value.Equals("11:00–12:00, 14:00–18:00") && week[2, 0].Value.Equals(""), "Read the migrated schedules into the appropriate weekday cells.");
                check(week.EditMode == DataGridViewEditMode.EditOnEnter, "Enter editing on the first cell selection.");
                check(defaultDuration.Text == "5" && specialDuration.Text == "120", "Existing settings adopt the current durations on upgrade.");
                var scheduler = new ScreenTimeoutScheduler(delegate { });
                DateTime testTime = new DateTime(2026, 11, 29, 20, 0, 0);
                form.ScreenTimeoutChanged += delegate {
                    Settings current = Settings.Load();
                    scheduler.Configure(current.EffectiveScreenTimeoutWindows, current.ScreenTimeoutDefaultMinutes, current.ScreenTimeoutSpecialMinutes);
                    form.ScreenTimeoutStatus = scheduler.Refresh(current.ScreenTimeoutEnabled, testTime, true);
                };
                toggle.Checked = true;
                Settings enabled = Settings.Load();
                check(enabled.ScreenTimeoutEnabled && !enabled.WidgetVisible && enabled.LeftOffset == 17, "The switch persists without losing existing settings.");
                check(status.Text.Contains("当前 2 小时") && status.Text.Contains("11/29 23:00"), "Show the applied timeout and next change.");

                defaultDuration.Text = "7";
                specialDuration.Text = "95";
                week[2, 5].Value = "14:00 至 15:45";
                week.CurrentCell = week[1, 0];
                week.Focus();
                if (!week.IsCurrentCellInEditMode) week.BeginEdit(false);
                var editor = (DataGridViewTextBoxEditingControl)week.EditingControl;
                check(editor != null, "Edit a day in the grid's inline editor.");
                editor.Text = "9:15-10:40，11:00 – 12:00; 14:00~18:00 20:30–22:45";
                var command = typeof(ScreenTimeoutPanel).GetMethod("ProcessCmdKey", flags);
                check((bool)command.Invoke(page, new object[] { new Message(), Keys.Control | Keys.S }), "Save from the inline editor with Ctrl+S.");
                var changed = Settings.Load();
                var saved = changed.EffectiveScreenTimeoutWindows;
                check(changed.ScreenTimeoutDefaultMinutes == 7 && changed.ScreenTimeoutSpecialMinutes == 95 && saved.Length == 22 &&
                    saved[0].StartMinute == 555 && saved[3].EndMinute == 1365 && saved[4].Weekday == DayOfWeek.Monday &&
                    saved[4].StartMinute == 660 && saved[21].DayType == ScreenTimeoutDayType.Holiday && saved[21].EndMinute == 945,
                    "One save commits both timeouts and independent edits across the table. " + feedback.Text);
                check(status.Text.Contains("当前 7 分钟") && status.Text.Contains("11/29 20:30"), "Saving recalculates the live rule immediately.");

                defaultDuration.Text = "8";
                week[1, 0].Value = "9:15-10:40, 09:30-11:00";
                save.PerformClick();
                check(feedback.Text.Contains("周日") && feedback.Text.Contains("重叠") &&
                    Settings.Load().ScreenTimeoutDefaultMinutes == 7 && Settings.Load().EffectiveScreenTimeoutWindows.Length == 22,
                    "Reject overlapping ranges with the exact day, without saving unrelated changes.");
                week.CancelEdit();
                week[1, 0].Value = "25:00-26:00";
                save.PerformClick();
                check(feedback.Text.Contains("格式") && Settings.Load().EffectiveScreenTimeoutWindows[0].StartMinute == 555,
                    "Reject invalid clock times without replacing the saved rule.");
                week.CancelEdit();
                week[1, 0].Value = "11:00-12:00, 14:00-18:00, 20:30-22:45";
                week[2, 5].Value = "";
                specialDuration.Text = "1.5";
                save.PerformClick();
                check(feedback.Text.Contains("整数分钟") && Settings.Load().ScreenTimeoutSpecialMinutes == 95 &&
                    Settings.Load().EffectiveScreenTimeoutWindows.Length == 22, "Reject invalid durations without clearing saved ranges.");
                testTime = testTime.AddMinutes(30);
                specialDuration.Text = "95";
                save.PerformClick();
                check(Settings.Load().ScreenTimeoutDefaultMinutes == 8 && Settings.Load().EffectiveScreenTimeoutWindows.Length == 20 &&
                    status.Text.Contains("当前 1 小时 35 分钟"), "Clearing a cell removes the holiday ranges and saving updates an active rule.");

                week.CurrentCell = null;
                week.ClearSelection();
                using (var screenshot = new Bitmap(page.Width, page.Height)) {
                    page.DrawToBitmap(screenshot, page.ClientRectangle);
                    screenshot.Save(Path.Combine(folder, "screen-timeout-page.png"));
                }
                form.Size = form.MinimumSize;
                Application.DoEvents();
                check(week.Rows.GetRowsHeight(DataGridViewElementStates.Visible) + week.ColumnHeadersHeight <= week.ClientSize.Height,
                    "All seven normal-use rows fit even at the minimum window size.");
                toggle.Checked = false;
                check(!Settings.Load().ScreenTimeoutEnabled && status.Text.Contains("已关闭"), "Disabling persists and updates the visible status.");
            }
        } finally {
            filePath.SetValue(null, originalPath);
            Environment.SetEnvironmentVariable("ENGLISH_INPUT_LOCK_DATA", originalInput);
        }
        SaveWeeklySettingsThroughUi(check);
    }

    static Settings SaveWeeklySettingsThroughUi(Action<bool,string> check)
    {
        string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screen-timeout-weekday-power-check");
        Directory.CreateDirectory(folder);
        string config = Path.Combine(folder, "settings.json");
        File.WriteAllText(config, "{\"ScreenTimeoutEnabled\":true,\"ScreenTimeoutWeeklyWindows\":[]}");
        RuntimeHelpers.RunClassConstructor(typeof(Settings).TypeHandle);
        FieldInfo filePath = typeof(Settings).GetField("FilePath");
        string originalPath = Settings.FilePath;
        try {
            filePath.SetValue(null, config);
            check(Settings.FilePath == config, "Keep the 14-rule test separate from the live settings.");
            var expected = IndependentWindows();
            using (var host = new Form { ClientSize = new Size(1150, 1000), ShowInTaskbar = false })
            using (var page = new ScreenTimeoutPanel(Settings.Load()) { Dock = DockStyle.Fill }) {
                host.Controls.Add(page);
                host.Show();
                Application.DoEvents();
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var week = (DataGridView)typeof(ScreenTimeoutPanel).GetField("week", flags).GetValue(page);
                var save = (ActionButton)typeof(ScreenTimeoutPanel).GetField("save", flags).GetValue(page);
                foreach (var window in expected) {
                    week[(int)window.DayType + 1, (int)window.Weekday].Value =
                        TimeSpan.FromMinutes(window.StartMinute).ToString(@"hh\:mm", CultureInfo.InvariantCulture) + "-" +
                        TimeSpan.FromMinutes(window.EndMinute).ToString(@"hh\:mm", CultureInfo.InvariantCulture);
                }
                save.PerformClick();
            }
            Settings loaded = Settings.Load();
            var actual = loaded.EffectiveScreenTimeoutWindows;
            check(actual.Length == expected.Length && expected.Zip(actual, (first, second) => first.Slot == second.Slot &&
                first.StartMinute == second.StartMinute && first.EndMinute == second.EndMinute).All(match => match),
                "Save and reload all 14 independent windows through the settings page.");
            return loaded;
        } finally {
            filePath.SetValue(null, originalPath);
        }
    }

    internal static void VerifyWindows(Action<bool,string> check)
    {
        Guid originalScheme = AcScreenTimeout.ActiveScheme();
        uint original = AcScreenTimeout.Read(originalScheme);
        var power = new AcScreenTimeout();
        var scheduler = new ScreenTimeoutScheduler(power.Apply);
        try {
            foreach (var row in Cases()) VerifyWindowsCase(scheduler, originalScheme, row.Item1, row.Item2, "Baseline", check);
            scheduler.Configure(CustomWindows(), ScreenTimeoutSchedule.InitialDefaultMinutes, ScreenTimeoutSchedule.InitialSpecialMinutes);
            DateTime friday = new DateTime(2026, 11, 27);
            var editedCases = new[] {
                Tuple.Create(friday.AddHours(20).AddMinutes(29), Short),
                Tuple.Create(friday.AddHours(20).AddMinutes(30), Long),
                Tuple.Create(friday.AddHours(23), Short),
                Tuple.Create(new DateTime(2026, 9, 25, 15, 30, 0), Long),
                Tuple.Create(new DateTime(2026, 9, 25, 20, 30, 0), Short),
                Tuple.Create(new DateTime(2026, 11, 29, 23, 0, 0), Long),
                Tuple.Create(new DateTime(2026, 11, 28, 23, 0, 0), Short),
                Tuple.Create(new DateTime(2026, 10, 10, 23, 0, 0), Long)
            };
            foreach (var row in editedCases) VerifyWindowsCase(scheduler, originalScheme, row.Item1, row.Item2, "Edited schedule", check);
            DateTime specialTime = friday.AddHours(20).AddMinutes(30);
            scheduler.Configure(CustomWindows(), 7, 95);
            VerifyWindowsCase(scheduler, originalScheme, specialTime.AddMinutes(-1), 420, "Custom default", check);
            VerifyWindowsCase(scheduler, originalScheme, specialTime, 5700, "Custom special", check);
            scheduler.Configure(CustomWindows(), 7, 0);
            VerifyWindowsCase(scheduler, originalScheme, specialTime, 0, "Never (special window)", check);
            VerifyWindowsCase(scheduler, originalScheme, friday.AddHours(23), 420, "Return to custom default", check);
            var weekly = SaveWeeklySettingsThroughUi(check);
            Console.WriteLine("Settings page saved and reloaded {0} independent weekday rules.", weekly.EffectiveScreenTimeoutWindows.Length);
            scheduler.Configure(weekly.EffectiveScreenTimeoutWindows, weekly.ScreenTimeoutDefaultMinutes, weekly.ScreenTimeoutSpecialMinutes);
            foreach (var row in IndependentCases()) VerifyWindowsCase(scheduler, originalScheme, row.Item1, row.Item2, "Independent weekday", check);
        }
        finally {
            if (AcScreenTimeout.ActiveScheme() != originalScheme) throw new InvalidOperationException("The active power plan changed. Restore the original plan's AC timeout separately: " + originalScheme + " = " + original);
            power.Apply(original);
            check(AcScreenTimeout.Read(originalScheme) == original, "Restore the original AC display timeout.");
            Console.WriteLine("Restored AC display timeout: {0} seconds ({1})", original, originalScheme);
        }
    }

    static void VerifyWindowsCase(ScreenTimeoutScheduler scheduler, Guid scheme, DateTime time, uint expected, string label, Action<bool,string> check)
    {
        check(AcScreenTimeout.ActiveScheme() == scheme, "Power plan changed during testing.");
        string status = scheduler.Refresh(true, time, true);
        uint actual = AcScreenTimeout.Read(scheme);
        check(!status.Contains("应用失败") && actual == expected, label + ": " + time + " expected " + expected + " seconds, read " + actual + ". " + status);
        Console.WriteLine("{0}: {1:yyyy-MM-dd HH:mm} Asia/Shanghai -> {2} seconds", label, time, actual);
    }
}
