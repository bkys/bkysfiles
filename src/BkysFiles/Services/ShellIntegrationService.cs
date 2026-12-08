using Microsoft.Win32;

namespace BkysFiles.Services;

/// <summary>当前用户级别的 Windows Shell 集成（注册表，无需管理员权限）。</summary>
public static class ShellIntegrationService
{
    private const string DirectoryShellKey = @"Software\Classes\Directory\shell";
    private const string DriveShellKey = @"Software\Classes\Drive\shell";
    private const string BackgroundShellKey = @"Software\Classes\Directory\Background\shell";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "bkysfiles";
    private const string DefaultFileManagerVerb = "bkysfiles";
    private const string ContextMenuVerb = "bkysfiles_open";

    public static string ExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "bkysfiles.exe");

    /// <summary>是否已注册为默认文件管理器（双击文件夹用 bkysfiles 打开）。</summary>
    public static bool IsDefaultFileManagerEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(DirectoryShellKey, false);
        return string.Equals(
            key?.GetValue(null) as string,
            DefaultFileManagerVerb,
            StringComparison.OrdinalIgnoreCase);
    }

    public static void SetDefaultFileManager(bool enabled)
    {
        if (enabled)
        {
            RegisterVerb($@"{DirectoryShellKey}\{DefaultFileManagerVerb}", "%1");
            RegisterVerb($@"{DriveShellKey}\{DefaultFileManagerVerb}", "%1");
            SetDefaultVerb(DirectoryShellKey, DefaultFileManagerVerb);
            SetDefaultVerb(DriveShellKey, DefaultFileManagerVerb);
        }
        else
        {
            DeleteTree($@"{DirectoryShellKey}\{DefaultFileManagerVerb}");
            DeleteTree($@"{DriveShellKey}\{DefaultFileManagerVerb}");
            ClearDefaultVerb(DirectoryShellKey, DefaultFileManagerVerb);
            ClearDefaultVerb(DriveShellKey, DefaultFileManagerVerb);
        }
    }

    /// <summary>是否已添加“在 bkysfiles 中打开”右键菜单。</summary>
    public static bool IsContextMenuEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(
            $@"{BackgroundShellKey}\{ContextMenuVerb}", false);
        return key is not null;
    }

    public static void SetContextMenu(bool enabled)
    {
        if (enabled)
        {
            RegisterVerb($@"{DirectoryShellKey}\{ContextMenuVerb}", "%1");
            RegisterVerb($@"{DriveShellKey}\{ContextMenuVerb}", "%1");
            RegisterVerb($@"{BackgroundShellKey}\{ContextMenuVerb}", "%V");
        }
        else
        {
            DeleteTree($@"{DirectoryShellKey}\{ContextMenuVerb}");
            DeleteTree($@"{DriveShellKey}\{ContextMenuVerb}");
            DeleteTree($@"{BackgroundShellKey}\{ContextMenuVerb}");
        }
    }

    /// <summary>是否已写入开机自启与 Win+E 拦截（应用启动时据此安装键盘钩子）。</summary>
    public static bool IsWinEEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
        return key?.GetValue(RunValueName) is string value
               && value.Contains("bkysfiles", StringComparison.OrdinalIgnoreCase);
    }

    public static void SetWinE(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (enabled)
        {
            key.SetValue(RunValueName, $"\"{ExecutablePath}\" --background");
        }
        else if (key.GetValue(RunValueName) is not null)
        {
            key.DeleteValue(RunValueName, false);
        }
    }

    private static void RegisterVerb(string subKey, string argumentToken)
    {
        using var key = Registry.CurrentUser.CreateSubKey(subKey, true);
        key?.SetValue(null, "在 bkysfiles 中打开");
        key?.SetValue("Icon", $"\"{ExecutablePath}\",0");

        using var command = key?.CreateSubKey("command", true);
        command?.SetValue(null, $"\"{ExecutablePath}\" \"{argumentToken}\"");
    }

    private static void SetDefaultVerb(string shellKey, string verb)
    {
        using var key = Registry.CurrentUser.CreateSubKey(shellKey, true);
        key?.SetValue(null, verb);
    }

    private static void ClearDefaultVerb(string shellKey, string verb)
    {
        using var key = Registry.CurrentUser.OpenSubKey(shellKey, true);
        if (key?.GetValue(null) is string current
            && string.Equals(current, verb, StringComparison.OrdinalIgnoreCase))
        {
            key.DeleteValue(string.Empty, false);
        }
    }

    private static void DeleteTree(string subKey)
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(subKey, false);
        }
        catch
        {
            // 注册表项不存在或无权限时忽略
        }
    }
}
