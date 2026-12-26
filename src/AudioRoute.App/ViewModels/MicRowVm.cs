namespace AudioRoute.App.ViewModels;

public sealed class MicRowVm
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Glyph { get; init; } = string.Empty;
    public string BadgeText { get; init; } = string.Empty;
    public string StateText { get; init; } = string.Empty;
    public bool IsDefaultAny { get; init; }
    public bool IsOnline { get; init; }
    public bool IsBluetooth { get; init; }
    public bool IsSelectable { get; init; }
    public bool IsOffline => !IsOnline;
    public string ToolTip { get; init; } = string.Empty;
    public string AutomationName { get; init; } = string.Empty;
}
