# 1.2.0 — 2026-11-30

- 新增「定时关屏」，按北京时间调整当前电源方案接通电源时的空闲关屏等待时间。默认和特殊时长均可设置，0 分钟表示从不因空闲关屏。
- 工作日和节假日各有独立的周日到周六规则。七行周表支持单击编辑、粘贴多个时段和一次保存，快捷键为 `Ctrl+S`。
- 内置中国大陆 2026、2027 年放假及补班安排。启用后在启动、时段切换和系统唤醒时重新计算。
- 定时关屏默认关闭。旧版监控配置、英文输入锁规则及安装身份继续兼容。

# 1.1.2 — 2026-11-11

- 多块硬盘分别保留主温度和设备来源；双盘在任务栏上下显示硬盘1、硬盘2，不再只显示最高温度。
- 固定按设备标识排序，温度变化不会互换编号；无温度或读数过期显示 —。设置页、悬停详情和运行诊断保留每块硬盘的数据。
- 设置页同一行展示CPU、GPU、内存、硬盘1、硬盘2五张平级卡片，型号各自标明，数值字体按统一参考宽度适配。
- 单盘沿用原任务栏布局；双盘增加硬盘列，支持有 GPU 和无 GPU 两种布局。超过两块时任务栏显示前两块，详情列出全部。

# 1.1.1 — 2026-10-23

- 修复桌面快捷方式启动器报告成功但设置窗口未显示的问题：使用同用户、同会话的命名事件唤起现有实例，不再依赖显示请求文件。
- 将前台激活权限传递给运行中的助手，并恢复、激活设置窗口；用户实测双击桌面图标已正常显示。
- 保留单实例及原有输入规则、监控设置和登录启动入口；普通登录在后台启动，不打开设置或重放历史显示请求。
- 实测从助手退出状态，经普通用户登录入口启动后监控与输入锁均启用；真实 Windows 重启尚未验证。

# 1.1.0 — 2026-10-23

- 产品名更新为「黑皮win助手」，统一硬件监控和指定程序英文输入锁的进程、托盘与设置窗口。
- 保留原输入规则、监控设置、安装身份和登录启动任务；新增普通启动器 --show 入口。
- 固定设置窗口默认、最小、最大尺寸及工作区约束，适配高 DPI 控件布局。
- 右键菜单精简为四项；按弹出窗口 DPI 使用系统菜单字号，宽度随文字计算，修正文字重叠及整体尺寸过大。
- GitHub 项目改名为 ZCWinAssistant；安装包沿用原 AppId 升级旧版，保留配置并清理旧监控快捷方式。

# 1.0.3 — 2026-10-20

- 增加 GPU 占用率、核心温度、设备来源与多 GPU 详情；支持周期性重新枚举及手动重新检测显卡坞。
- 三列从左到右为 CPU、GPU、内存/硬盘；上下分别显示占用率和温度。
- 启用 .NET Framework 4.7.2 / WinForms PerMonitorV2 缩放，修正右键菜单的高 DPI 初始化方式。
- 增加 GPU 选择、过期读数及布局检查；记录风扇曲线可行性，未启用调速。
- 实测和未验证边界见 [开发记录](docs/2026-10-20-gpu-dpi.md)。

# 1.0.2

- 产品显示名与发布包统一为 WinTaskbarMonitor。
- 保留安装身份、设置与自启动标识，支持原地升级。

# Changelog

## 1.0.1 — 2026-09-10

- Optional sign-in startup, visible and controllable in Task Manager's Startup apps.
- Non-elevated startup launcher with the original multi-resolution native icon; it starts the authorized elevated task after 15 seconds.
- Installation-scoped startup registration and uninstall cleanup, without fixed user names or application paths.
- Protect existing installations from the installer validation script.

## 1.0.0 — 2026-09-09

- Two-row CPU usage, memory usage, CPU temperature and disk temperature display beside Windows 11 weather.
- Compact label/value spacing, wider column spacing and consistent `°C` typography.
- Original multi-resolution application and notification-area icon.
- Background sampling, stale-reading placeholders, theme/DPI adaptation and position adjustments.
- Signed PawnIO 2.2.0 optional dependency; LibreHardwareMonitor 0.9.6 integration.
- Windows x64 installer, portable ZIP and SHA256 checksums.
