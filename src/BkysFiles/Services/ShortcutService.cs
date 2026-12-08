using Avalonia.Input;
using BkysFiles.Models;

namespace BkysFiles.Services;

public static class ShortcutActions
{
    public const string NewTab = "NewTab";
    public const string CloseTab = "CloseTab";
    public const string NextTab = "NextTab";
    public const string PreviousTab = "PreviousTab";
    public const string EditPath = "EditPath";
    public const string Filter = "Filter";
    public const string Refresh = "Refresh";
    public const string Back = "Back";
    public const string Forward = "Forward";
    public const string Up = "Up";
    public const string Open = "Open";
    public const string Properties = "Properties";
    public const string SelectAll = "SelectAll";
    public const string Copy = "Copy";
    public const string Cut = "Cut";
    public const string Paste = "Paste";
    public const string CopyPath = "CopyPath";
    public const string Rename = "Rename";
    public const string NewFolder = "NewFolder";
    public const string Delete = "Delete";
    public const string DeletePermanently = "DeletePermanently";
    public const string ToggleDualPane = "ToggleDualPane";
    public const string TogglePreview = "TogglePreview";
    public const string ActivateLeftPane = "ActivateLeftPane";
    public const string ActivateRightPane = "ActivateRightPane";
    public const string ToggleTheme = "ToggleTheme";
    public const string Settings = "Settings";
}

public sealed record ShortcutDefinition(string Id, string Category, string Name, string DefaultGesture);

/// <summary>快捷键定义、解析与匹配。</summary>
public static class ShortcutService
{
    public static IReadOnlyList<ShortcutDefinition> Definitions { get; } = new[]
    {
        new ShortcutDefinition(ShortcutActions.NewTab, "标签页", "新建标签页", "Control+T"),
        new ShortcutDefinition(ShortcutActions.CloseTab, "标签页", "关闭标签页", "Control+W"),
        new ShortcutDefinition(ShortcutActions.NextTab, "标签页", "下一个标签页", "Control+Tab"),
        new ShortcutDefinition(ShortcutActions.PreviousTab, "标签页", "上一个标签页", "Control+Shift+Tab"),
        new ShortcutDefinition(ShortcutActions.EditPath, "导航", "编辑路径", "Control+L"),
        new ShortcutDefinition(ShortcutActions.Filter, "导航", "筛选文件", "Control+F"),
        new ShortcutDefinition(ShortcutActions.Back, "导航", "后退", "Alt+Left"),
        new ShortcutDefinition(ShortcutActions.Forward, "导航", "前进", "Alt+Right"),
        new ShortcutDefinition(ShortcutActions.Up, "导航", "上一级", "Back"),
        new ShortcutDefinition(ShortcutActions.Refresh, "导航", "刷新", "F5"),
        new ShortcutDefinition(ShortcutActions.Open, "文件操作", "打开", "Return"),
        new ShortcutDefinition(ShortcutActions.Copy, "文件操作", "复制", "Control+C"),
        new ShortcutDefinition(ShortcutActions.Cut, "文件操作", "剪切", "Control+X"),
        new ShortcutDefinition(ShortcutActions.Paste, "文件操作", "粘贴", "Control+V"),
        new ShortcutDefinition(ShortcutActions.CopyPath, "文件操作", "复制路径", "Control+Shift+C"),
        new ShortcutDefinition(ShortcutActions.Rename, "文件操作", "重命名", "F2"),
        new ShortcutDefinition(ShortcutActions.NewFolder, "文件操作", "新建文件夹", "Control+Shift+N"),
        new ShortcutDefinition(ShortcutActions.Delete, "文件操作", "移到回收站", "Delete"),
        new ShortcutDefinition(ShortcutActions.DeletePermanently, "文件操作", "永久删除", "Shift+Delete"),
        new ShortcutDefinition(ShortcutActions.Properties, "文件操作", "属性", "Alt+Return"),
        new ShortcutDefinition(ShortcutActions.SelectAll, "文件操作", "全选", "Control+A"),
        new ShortcutDefinition(ShortcutActions.ToggleDualPane, "视图", "切换双栏", "Control+D"),
        new ShortcutDefinition(ShortcutActions.TogglePreview, "视图", "切换预览", "Control+P"),
        new ShortcutDefinition(ShortcutActions.ActivateLeftPane, "视图", "激活左栏", "Control+1"),
        new ShortcutDefinition(ShortcutActions.ActivateRightPane, "视图", "激活右栏", "Control+2"),
        new ShortcutDefinition(ShortcutActions.ToggleTheme, "视图", "切换主题", "Control+Shift+L"),
        new ShortcutDefinition(ShortcutActions.Settings, "视图", "打开设置", "Control+OemComma")
    };

    private static readonly Dictionary<string, KeyGesture?> ParsedCache = new(StringComparer.Ordinal);

    public static void EnsureDefaults(AppSettings settings)
    {
        settings.Shortcuts ??= new Dictionary<string, string>();

        foreach (var definition in Definitions)
        {
            if (!settings.Shortcuts.ContainsKey(definition.Id))
            {
                settings.Shortcuts[definition.Id] = definition.DefaultGesture;
            }
        }
    }

    public static string GetGesture(AppSettings settings, string id)
    {
        if (settings.Shortcuts is not null &&
            settings.Shortcuts.TryGetValue(id, out var gesture) &&
            !string.IsNullOrWhiteSpace(gesture))
        {
            return gesture;
        }

        return Find(id)?.DefaultGesture ?? string.Empty;
    }

    public static void SetGesture(AppSettings settings, string id, string gesture)
    {
        settings.Shortcuts ??= new Dictionary<string, string>();
        settings.Shortcuts[id] = gesture;
    }

    public static void ResetAll(AppSettings settings)
    {
        settings.Shortcuts = Definitions.ToDictionary(
            definition => definition.Id, definition => definition.DefaultGesture);
    }

    public static bool Matches(AppSettings settings, string id, KeyEventArgs e)
    {
        var gesture = TryParse(GetGesture(settings, id));
        if (gesture is null) return false;

        return gesture.Key == e.Key && Normalize(gesture.KeyModifiers) == Normalize(e.KeyModifiers);
    }

    /// <summary>把按键事件转换为可解析的手势字符串；无效组合返回 null。</summary>
    public static string? Capture(KeyEventArgs e)
    {
        var key = e.Key;
        if (IsModifierKey(key)) return null;
        if (key is Key.Escape or Key.None) return null;

        var modifiers = Normalize(e.KeyModifiers);

        if (modifiers == KeyModifiers.None && !IsBareKeyAllowed(key))
        {
            return null;
        }

        return new KeyGesture(key, modifiers).ToString();
    }

    /// <summary>把存储的手势转换为界面展示文本，如 Control+OemComma → Ctrl+,。</summary>
    public static string FormatDisplay(string? gesture)
    {
        var parsed = TryParse(gesture);
        return parsed is null ? gesture ?? string.Empty : Describe(parsed);
    }

    public static string Describe(KeyGesture gesture)
    {
        var parts = new List<string>(5);
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Win");
        parts.Add(DescribeKey(gesture.Key));
        return string.Join("+", parts);
    }

    private static ShortcutDefinition? Find(string id) =>
        Definitions.FirstOrDefault(definition => definition.Id == id);

    private static KeyGesture? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (ParsedCache.TryGetValue(text, out var cached)) return cached;

        KeyGesture? gesture = null;
        try
        {
            gesture = KeyGesture.Parse(text);
        }
        catch
        {
            // 忽略无效的快捷键字符串
        }

        ParsedCache[text] = gesture;
        return gesture;
    }

    private static KeyModifiers Normalize(KeyModifiers modifiers) =>
        modifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Meta);

    private static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftShift or Key.RightShift or
        Key.LeftAlt or Key.RightAlt or
        Key.LWin or Key.RWin or
        Key.Apps;

    private static bool IsBareKeyAllowed(Key key)
    {
        if (key is Key.Delete or Key.Insert or Key.Return or Key.Back) return true;

        var value = (int)key;
        return value >= (int)Key.F1 && value <= (int)Key.F24;
    }

    private static string DescribeKey(Key key) => key switch
    {
        Key.Return => "Enter",
        Key.Back => "Backspace",
        Key.Escape => "Esc",
        Key.Space => "Space",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemMinus => "-",
        Key.OemPlus => "+",
        Key.OemQuestion => "/",
        Key.OemSemicolon => ";",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemPipe => "\\",
        Key.OemQuotes => "'",
        Key.OemTilde => "`",
        Key.D0 => "0",
        Key.D1 => "1",
        Key.D2 => "2",
        Key.D3 => "3",
        Key.D4 => "4",
        Key.D5 => "5",
        Key.D6 => "6",
        Key.D7 => "7",
        Key.D8 => "8",
        Key.D9 => "9",
        _ => key.ToString()
    };
}
