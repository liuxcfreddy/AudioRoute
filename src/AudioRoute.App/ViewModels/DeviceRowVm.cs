namespace AudioRoute.App.ViewModels;

public sealed class DeviceRowVm
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Glyph { get; init; } = string.Empty;
    public string BadgeText { get; init; } = string.Empty;
    public string StateText { get; init; } = string.Empty;
    public string ToggleText { get; init; } = "隐藏";
    public string ToggleAutomationName { get; init; } = string.Empty;
    public string ToolTip { get; init; } = string.Empty;
    public bool IsHidden { get; init; }
    public bool IsOnline { get; init; }
    public bool IsDefault { get; init; }
    public bool IsPlaybackDevice { get; init; }
    public bool CanSetDefault { get; init; }
    public string DefaultAutomationName { get; init; } = string.Empty;
    public bool ShowBadge => !string.IsNullOrEmpty(BadgeText);
    public bool ShowHiddenBadge => IsHidden;
}
