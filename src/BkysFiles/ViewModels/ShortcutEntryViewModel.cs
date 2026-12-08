using BkysFiles.Models;
using BkysFiles.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BkysFiles.ViewModels;

public sealed partial class ShortcutEntryViewModel : ObservableObject
{
    private readonly AppSettings _settings;

    public ShortcutEntryViewModel(ShortcutDefinition definition, AppSettings settings, Action onChanged)
    {
        _settings = settings;
        Id = definition.Id;
        Name = definition.Name;
        Category = definition.Category;
        _gesture = ShortcutService.GetGesture(settings, definition.Id);
        OnChanged = onChanged;
    }

    public string Id { get; }

    public string Name { get; }

    public string Category { get; }

    public Action OnChanged { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayGesture))]
    private string _gesture = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayGesture))]
    private bool _isRecording;

    public string DisplayGesture =>
        IsRecording ? "按下快捷键…" : ShortcutService.FormatDisplay(Gesture);

    partial void OnGestureChanged(string value)
    {
        ShortcutService.SetGesture(_settings, Id, value);
        OnChanged();
    }
}
