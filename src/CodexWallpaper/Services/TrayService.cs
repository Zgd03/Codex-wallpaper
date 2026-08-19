using CodexWallpaper.Models;
using Forms = System.Windows.Forms;

namespace CodexWallpaper.Services;

internal sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _enabledItem;
    private readonly Forms.ToolStripMenuItem _pauseItem;
    private readonly Forms.ToolStripMenuItem _restoreItem;
    private readonly Forms.ToolStripMenuItem _startupItem;

    public TrayService(
        Action showSettings,
        Action toggleEnabled,
        Action togglePause,
        Action toggleRestore,
        Action toggleStartup,
        Action exitController,
        Action fullyStopAndExit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开设置", null, (_, _) => showSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        _enabledItem = new Forms.ToolStripMenuItem("启用壁纸", null, (_, _) => toggleEnabled());
        _pauseItem = new Forms.ToolStripMenuItem("暂停动态壁纸", null, (_, _) => togglePause());
        _restoreItem = new Forms.ToolStripMenuItem("立即恢复 Codex", null, (_, _) => toggleRestore());
        _startupItem = new Forms.ToolStripMenuItem("登录后启动", null, (_, _) => toggleStartup());
        menu.Items.Add(_enabledItem);
        menu.Items.Add(_pauseItem);
        menu.Items.Add(_restoreItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出控制界面（壁纸继续）", null, (_, _) => exitController());
        menu.Items.Add("完全停止壁纸并退出", null, (_, _) => fullyStopAndExit());

        _icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "Codex Wallpaper",
            ContextMenuStrip = menu,
            Visible = true
        };
        _icon.DoubleClick += (_, _) => showSettings();
    }

    public void Update(
        AppSettings settings,
        bool isPaused,
        bool isTemporarilyRestored,
        WallpaperStatus? status = null)
    {
        _enabledItem.Checked = settings.Enabled;
        _pauseItem.Checked = isPaused;
        _restoreItem.Text = isTemporarilyRestored ? "重新应用壁纸" : "立即恢复 Codex";
        _startupItem.Checked = settings.LaunchAtLogin;
        if (status is not null)
        {
            var tooltip = $"Codex Wallpaper - {status.Message}";
            _icon.Text = tooltip.Length <= 63 ? tooltip : tooltip[..63];
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
