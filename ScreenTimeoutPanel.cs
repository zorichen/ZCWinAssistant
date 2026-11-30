using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed class ScreenTimeoutPanel : Panel
{
    internal const int PageHeight = 472;
    static readonly string[] Weekdays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
    static readonly string[] DayTypes = { "工作日", "节假日" };
    static readonly Regex RangePattern = new Regex(@"([0-9]{1,2}[:：][0-9]{2})\s*[-–—−~～至]\s*([0-9]{1,2}[:：][0-9]{2})");
    static readonly Color Selection = Color.FromArgb(220, 234, 248), Header = Color.FromArgb(237, 242, 248);
    readonly Settings settings;
    readonly SettingsCard toolbar = new SettingsCard(), schedule = new SettingsCard();
    readonly ToggleSwitch enabled = new ToggleSwitch("启用定时关屏");
    readonly Label title = Ui.Label("启用定时关屏", 10, true);
    readonly Label status = Ui.Label("已关闭 · Windows 保留当前关屏超时", 9);
    readonly Label defaultLabel = Ui.Label("默认等待", 10, true), specialLabel = Ui.Label("特殊等待", 10, true);
    readonly Label defaultUnit = Ui.Label("分钟", 9), specialUnit = Ui.Label("分钟", 9);
    readonly Label zeroHint = Ui.Label("0 分钟＝从不关屏", 9);
    readonly TextBox defaultDuration = DurationInput("默认关屏等待时间，分钟");
    readonly TextBox specialDuration = DurationInput("特殊关屏等待时间，分钟");
    readonly Label heading = Ui.Label("特殊时段", 11, true);
    readonly Label hint = Ui.Label("单击编辑 · 多段用逗号分隔 · 留空用默认值", 9);
    readonly Label scope = Ui.Label("北京时间 · 普通周日和补班周末用工作日，普通周六和放假用节假日。", 9);
    readonly Label feedback = Ui.Label("", 9);
    readonly DataGridView week = new DataGridView();
    readonly ActionButton save;
    bool updating;

    internal event Action ScheduleChanged;
    internal string Status
    {
        get { return status.Text; }
        set { if (status.Text != value) status.Text = value; }
    }

    internal ScreenTimeoutPanel(Settings settings)
    {
        this.settings = settings;
        BackColor = Ui.Background;
        status.ForeColor = defaultUnit.ForeColor = specialUnit.ForeColor = zeroHint.ForeColor = hint.ForeColor = scope.ForeColor = Ui.Muted;
        hint.TextAlign = ContentAlignment.MiddleRight;
        save = new ActionButton("保存设置", delegate { SaveSettings(); }) { Primary = true, AccessibleDescription = "保存关屏等待时间和一周时段，快捷键 Ctrl+S" };
        Controls.AddRange(new Control[] { toolbar, schedule });
        toolbar.Controls.AddRange(new Control[] { enabled, title, status, save, defaultLabel, defaultDuration, defaultUnit,
            specialLabel, specialDuration, specialUnit, zeroHint });
        schedule.Controls.AddRange(new Control[] { heading, hint, week, scope, feedback });

        BuildWeek();
        enabled.Checked = settings.ScreenTimeoutEnabled;
        enabled.CheckedChanged += SetEnabled;
        LoadDraft();
        defaultDuration.TextChanged += delegate { DraftChanged(); };
        specialDuration.TextChanged += delegate { DraftChanged(); };
        Resize += delegate { LayoutPage(); };
    }

    void BuildWeek()
    {
        week.AccessibleName = "一周关屏特殊时段";
        week.Font = new Font("Microsoft YaHei UI", 9);
        week.BackgroundColor = Color.White;
        week.BorderStyle = BorderStyle.None;
        week.GridColor = Ui.Border;
        week.RowHeadersVisible = false;
        week.AllowUserToAddRows = week.AllowUserToDeleteRows = week.AllowUserToResizeRows = week.AllowUserToResizeColumns = false;
        week.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        week.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
        week.CellBorderStyle = DataGridViewCellBorderStyle.Single;
        week.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        week.EnableHeadersVisualStyles = false;
        week.ColumnHeadersDefaultCellStyle.BackColor = Header;
        week.ColumnHeadersDefaultCellStyle.ForeColor = Ui.Ink;
        week.ColumnHeadersDefaultCellStyle.SelectionBackColor = Header;
        week.DefaultCellStyle.ForeColor = week.DefaultCellStyle.SelectionForeColor = Ui.Ink;
        week.DefaultCellStyle.SelectionBackColor = Selection;
        week.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        week.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 251, 253);
        week.SelectionMode = DataGridViewSelectionMode.CellSelect;
        week.EditMode = DataGridViewEditMode.EditOnEnter;
        week.MultiSelect = false;
        week.StandardTab = false;
        week.Columns.Add(new DataGridViewTextBoxColumn {
            HeaderText = "星期", ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = { ForeColor = Ui.Muted, WrapMode = DataGridViewTriState.False }
        });
        foreach (string type in DayTypes) {
            week.Columns.Add(new DataGridViewTextBoxColumn {
                HeaderText = type, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }
        foreach (string day in Weekdays) week.Rows.Add(day, "", "");
        week.CellPainting += PaintEmptyRange;
        week.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs args) {
            if (args.RowIndex >= 0 && args.ColumnIndex > 0) {
                week[args.ColumnIndex, args.RowIndex].ErrorText = "";
                DraftChanged();
            }
        };
    }

    void PaintEmptyRange(object sender, DataGridViewCellPaintingEventArgs args)
    {
        if (args.RowIndex < 0 || args.ColumnIndex < 1 || !string.IsNullOrEmpty(args.Value as string)) return;
        args.Paint(args.ClipBounds, args.PaintParts & ~DataGridViewPaintParts.ContentForeground);
        Rectangle bounds = args.CellBounds;
        int inset = args.CellStyle.Padding.Left;
        bounds.X += inset;
        bounds.Width -= inset;
        TextRenderer.DrawText(args.Graphics, "—", args.CellStyle.Font, bounds, Ui.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        args.Handled = true;
    }

    void LayoutPage()
    {
        double width = ClientSize.Width * 96.0 / DeviceDpi;
        Ui.Put(toolbar, this, 0, 0, width, 90);
        Ui.Put(enabled, toolbar, 16, 12, 45, 27);
        Ui.Put(title, toolbar, 69, 10, 96, 30);
        Ui.Put(status, toolbar, 165, 10, width - 287, 30);
        Ui.Put(save, toolbar, width - 110, 11, 94, 31);
        Ui.Put(defaultLabel, toolbar, 18, 52, 66, 24);
        Ui.Put(defaultDuration, toolbar, 89, 52, 64, 26);
        Ui.Put(defaultUnit, toolbar, 158, 52, 34, 24);
        Ui.Put(specialLabel, toolbar, 210, 52, 66, 24);
        Ui.Put(specialDuration, toolbar, 281, 52, 64, 26);
        Ui.Put(specialUnit, toolbar, 350, 52, 34, 24);
        Ui.Put(zeroHint, toolbar, 400, 52, width - 416, 24);

        Ui.Put(schedule, this, 0, 102, width, 356);
        Ui.Put(heading, schedule, 16, 7, 110, 28);
        Ui.Put(hint, schedule, 130, 7, width - 147, 28);
        Ui.Put(week, schedule, 16, 40, width - 32, 263);
        week.Columns[0].Width = Ui.Px(week, 59);
        week.Columns[1].FillWeight = 54;
        week.Columns[2].FillWeight = 46;
        week.ColumnHeadersHeight = Ui.Px(week, 32);
        week.ColumnHeadersDefaultCellStyle.Padding = new Padding(Ui.Px(week, 9), 0, Ui.Px(week, 8), 0);
        week.DefaultCellStyle.Padding = new Padding(Ui.Px(week, 9), Ui.Px(week, 3), Ui.Px(week, 8), Ui.Px(week, 3));
        foreach (DataGridViewRow row in week.Rows) row.MinimumHeight = Ui.Px(week, 32);
        Ui.Put(scope, schedule, 16, 307, width - 32, 22);
        Ui.Put(feedback, schedule, 16, 328, width - 32, 22);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != (Keys.Control | Keys.S)) return base.ProcessCmdKey(ref msg, keyData);
        SaveSettings();
        return true;
    }

    void LoadDraft()
    {
        updating = true;
        var windows = settings.EffectiveScreenTimeoutWindows.ToLookup(window => window.Slot);
        for (int day = 0; day < Weekdays.Length; day++) {
            for (int type = 0; type < DayTypes.Length; type++) {
                int slot = ScreenTimeoutSchedule.Slot((ScreenTimeoutDayType)type, (DayOfWeek)day);
                week[type + 1, day].Value = string.Join(", ", windows[slot].Select(window =>
                    FormatTime(window.StartMinute) + "–" + FormatTime(window.EndMinute)));
            }
        }
        defaultDuration.Text = settings.ScreenTimeoutDefaultMinutes.ToString(CultureInfo.InvariantCulture);
        specialDuration.Text = settings.ScreenTimeoutSpecialMinutes.ToString(CultureInfo.InvariantCulture);
        updating = false;
    }

    void DraftChanged()
    {
        if (!updating) SetFeedback("有未保存的修改", false);
    }

    void SaveSettings()
    {
        if (week.IsCurrentCellInEditMode && !week.EndEdit()) return;
        int standard, special;
        if (!TryReadDuration(defaultDuration, out standard)) {
            ShowDurationError(defaultDuration, "默认等待");
            return;
        }
        if (!TryReadDuration(specialDuration, out special)) {
            ShowDurationError(specialDuration, "特殊等待");
            return;
        }

        var proposed = new List<ScreenTimeoutWindow>();
        for (int type = 0; type < DayTypes.Length; type++) {
            for (int day = 0; day < Weekdays.Length; day++) {
                var cell = week[type + 1, day];
                var ranges = ReadRanges(cell.Value as string, (ScreenTimeoutDayType)type, (DayOfWeek)day);
                ScreenTimeoutWindow[] normalized;
                string error;
                if (!ScreenTimeoutSchedule.TryNormalize(ranges, out normalized, out error)) {
                    string message = ranges == null ? "时段格式应为 11:00-12:00，多段用逗号分隔。" : error;
                    cell.ErrorText = message;
                    week.CurrentCell = cell;
                    SetFeedback(Weekdays[day] + " · " + DayTypes[type] + "　" + message, true);
                    return;
                }
                cell.ErrorText = "";
                proposed.AddRange(normalized);
            }
        }

        int previousDefault = settings.ScreenTimeoutDefaultMinutes;
        int previousSpecial = settings.ScreenTimeoutSpecialMinutes;
        var previousWindows = settings.ScreenTimeoutWeeklyWindows;
        settings.ScreenTimeoutDefaultMinutes = standard;
        settings.ScreenTimeoutSpecialMinutes = special;
        settings.ScreenTimeoutWeeklyWindows = proposed.ToArray();
        if (!TrySaveSettings()) {
            settings.ScreenTimeoutDefaultMinutes = previousDefault;
            settings.ScreenTimeoutSpecialMinutes = previousSpecial;
            settings.ScreenTimeoutWeeklyWindows = previousWindows;
            return;
        }

        LoadDraft();
        SetFeedback("设置已保存", false);
        if (ScheduleChanged != null) ScheduleChanged();
    }

    void ShowDurationError(TextBox input, string label)
    {
        input.Focus();
        input.SelectAll();
        SetFeedback(label + "须填写有效的整数分钟，0 表示从不关屏。", true);
    }

    void SetEnabled(object sender, EventArgs args)
    {
        if (updating) return;
        bool previous = settings.ScreenTimeoutEnabled;
        settings.ScreenTimeoutEnabled = enabled.Checked;
        if (!TrySaveSettings()) {
            settings.ScreenTimeoutEnabled = previous;
            updating = true;
            enabled.Checked = previous;
            updating = false;
            return;
        }
        if (ScheduleChanged != null) ScheduleChanged();
    }

    bool TrySaveSettings()
    {
        try { settings.Save(); return true; }
        catch (Exception) {
            SetFeedback("保存失败，请检查设置目录后重试。", true);
            return false;
        }
    }

    void SetFeedback(string text, bool error)
    {
        feedback.ForeColor = error ? Color.Firebrick : Ui.Muted;
        feedback.Text = text;
    }

    static TextBox DurationInput(string name)
    {
        return new TextBox { AccessibleName = name, Font = new Font("Microsoft YaHei UI", 9), MaxLength = 8,
            TextAlign = HorizontalAlignment.Center, BorderStyle = BorderStyle.FixedSingle };
    }

    static bool TryReadDuration(TextBox input, out int minutes)
    {
        return int.TryParse(input.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out minutes) &&
            minutes <= ScreenTimeoutSchedule.MaxTimeoutMinutes;
    }

    static string FormatTime(int minute)
    {
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", minute / 60, minute % 60);
    }

    static ScreenTimeoutWindow[] ReadRanges(string input, ScreenTimeoutDayType type, DayOfWeek day)
    {
        if (string.IsNullOrWhiteSpace(input)) return new ScreenTimeoutWindow[0];
        string text = input.Trim();
        var windows = new List<ScreenTimeoutWindow>();
        int lastEnd = 0;
        foreach (Match range in RangePattern.Matches(text)) {
            if ((lastEnd != 0 && range.Index == lastEnd) ||
                !text.Substring(lastEnd, range.Index - lastEnd).All(IsSeparator)) return null;
            int start, end;
            if (!TryReadTime(range.Groups[1].Value, out start) || !TryReadTime(range.Groups[2].Value, out end)) return null;
            windows.Add(new ScreenTimeoutWindow { DayType = type, Weekday = day, StartMinute = start, EndMinute = end });
            lastEnd = range.Index + range.Length;
        }
        return windows.Count > 0 && text.Substring(lastEnd).All(IsSeparator) ? windows.ToArray() : null;
    }

    static bool IsSeparator(char value)
    {
        return char.IsWhiteSpace(value) || value == ',' || value == '，' || value == '、' || value == ';' || value == '；';
    }

    static bool TryReadTime(string value, out int total)
    {
        total = 0;
        string[] parts = value.Split(':', '：');
        int hour = int.Parse(parts[0], CultureInfo.InvariantCulture);
        int minute = int.Parse(parts[1], CultureInfo.InvariantCulture);
        if (minute >= 60 || hour > 24 || (hour == 24 && minute != 0)) return false;
        total = hour * 60 + minute;
        return true;
    }
}
