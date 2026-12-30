using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AudioRoute.App.Core;
using AudioRoute.App.Models;

namespace AudioRoute.App.Shell;

public partial class FlyoutWindow
{    // ------------------------------------------------------------ device picker overlay

    private void OpenDevicePicker(string appKey)
    {
        var app = _snapshot.Apps.FirstOrDefault(a => string.Equals(a.Key, appKey, StringComparison.OrdinalIgnoreCase));
        if (app is null) return;
        if (!_snapshot.PolicyAvailable)
        {
            ShowFooterMessage("按应用改道接口不可用，请打开系统音量合成器手动选择输出", true, 5);
            return;
        }

        _pickerMode = PickerModeApp;
        _pickerAppKey = appKey;
        PickerTitle.Text = "选择输出设备";
        PickerSubtitle.Text = app.DisplayName;

        var devices = _snapshot.PlaybackDevices
            .Where(d => !d.IsHidden && d.IsOnline)
            .OrderByDescending(d => string.Equals(d.Id, app.PrimaryEndpointId, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        PopulatePicker(devices, d => string.Equals(d.Id, app.PrimaryEndpointId, StringComparison.OrdinalIgnoreCase), "把输出设为：", showDefaultBadge: true);
        PickerItemsPanel.Children.Insert(0, CreateFollowDefaultOption(app));
        PickerItemsPanel.Children.Insert(1, new Border
        {
            Height = 1,
            Background = (Brush)FindResource("AR.Divider"),
            Margin = new Thickness(2, 4, 2, 6)
        });
        OpenOverlay();
    }

    /// <summary>Top option in the per-app picker: no dedicated route, follow the Windows default output.</summary>
    private Button CreateFollowDefaultOption(AudioAppItem app)
    {
        var followsDefault = !app.HasRoute;
        var defaultLabel = string.IsNullOrWhiteSpace(_snapshot.DefaultPlaybackName)
            ? "未检测到默认输出"
            : DeviceDisplay.ShortName(_snapshot.DefaultPlaybackName);
        var btn = new Button
        {
            Style = (Style)FindResource("AR.Button.Ghost"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 9, 10, 9),
            Margin = new Thickness(0, 0, 0, 2),
            Tag = app.Key,
            Background = followsDefault ? (Brush)FindResource("AR.AccentSoft") : Brushes.Transparent
        };
        btn.Click += FollowDefault_Click;
        System.Windows.Automation.AutomationProperties.SetName(btn, "把输出设为：系统默认" + (followsDefault ? "（当前）" : string.Empty));
        System.Windows.Automation.AutomationProperties.SetHelpText(btn, "跟随系统默认输出：当前 " + (_snapshot.DefaultPlaybackName ?? "无"));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });

        var glyph = new TextBlock
        {
            Text = "\uE72C",
            Style = (Style)FindResource("AR.IconText"),
            Foreground = followsDefault ? (Brush)FindResource("AR.Accent") : (Brush)FindResource("AR.Text.Secondary")
        };
        Grid.SetColumn(glyph, 0);
        grid.Children.Add(glyph);

        var texts = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        texts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        texts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var name = new TextBlock
        {
            Text = "系统默认",
            FontSize = 13,
            FontWeight = followsDefault ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(name, 0);
        texts.Children.Add(name);
        var hint = new TextBlock
        {
            Text = "跟随默认输出 · 当前 " + defaultLabel,
            FontSize = 10.5,
            Foreground = (Brush)FindResource("AR.Text.Tertiary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7, 0, 0, 0),
            ToolTip = _snapshot.DefaultPlaybackName
        };
        Grid.SetColumn(hint, 1);
        texts.Children.Add(hint);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);

        var check = new TextBlock
        {
            Text = followsDefault ? "\uE73E" : string.Empty,
            FontFamily = (FontFamily)FindResource("AR.Font.Icon"),
            FontSize = 12,
            Foreground = (Brush)FindResource("AR.Accent"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(check, 2);
        grid.Children.Add(check);

        btn.Content = grid;
        return btn;
    }

    private async void FollowDefault_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string appKey }) return;
        var appName = _snapshot.Apps.FirstOrDefault(a => string.Equals(a.Key, appKey, StringComparison.OrdinalIgnoreCase))?.DisplayName ?? "应用";
        CloseOverlay();
        OperationResult result;
        try
        {
            result = await Task.Run(() => _controller.ClearRoute(appKey));
        }
        catch (Exception ex)
        {
            result = OperationResult.Fail("切换为系统默认时出错：" + ex.Message);
        }

        ShowFooterMessage(result.Success ? result.Message : $"{appName}：{result.Message}", !result.Success, result.Success ? 3.2 : 5.0);
        RefreshFromController();
    }

    private void OpenDefaultOutputPicker()
    {
        if (!_snapshot.DefaultDeviceAvailable)
        {
            ShowFooterMessage("默认设备切换接口不可用，请打开 Windows 声音设置手动切换", true, 5);
            return;
        }

        var devices = PlaybackOutputList.ForSwitcher(_snapshot.PlaybackDevices);
        if (devices.Count == 0)
        {
            ShowFooterMessage("没有可用的播放设备", true, 4);
            return;
        }

        _pickerMode = PickerModeDefaultOutput;
        _pickerAppKey = null;
        PickerTitle.Text = "切换系统默认输出";
        PickerSubtitle.Text = "当前：" + (string.IsNullOrWhiteSpace(_snapshot.DefaultPlaybackName) ? "无" : _snapshot.DefaultPlaybackName);
        PopulatePicker(devices, d => string.Equals(d.Id, _snapshot.DefaultPlaybackId, StringComparison.OrdinalIgnoreCase), "设为系统默认输出：", showDefaultBadge: false);
        OpenOverlay();
    }

    private void OpenOverlay()
    {
        _overlayOpen = true;
        OverlayLayer.Visibility = Visibility.Visible;
        OverlayChanged?.Invoke(true);
    }

    private void PopulatePicker(List<AudioDeviceItem> devices, Func<AudioDeviceItem, bool> isCurrentSelector, string automationPrefix, bool showDefaultBadge)
    {
        PickerItemsPanel.Children.Clear();
        if (devices.Count == 0)
        {
            PickerItemsPanel.Children.Add(new TextBlock
            {
                Text = "没有可用的播放设备。",
                FontSize = 13,
                Foreground = (Brush)FindResource("AR.Text.Secondary"),
                Margin = new Thickness(4, 12, 4, 12)
            });
        }

        foreach (var device in devices)
        {
            var isCurrent = isCurrentSelector(device);
            var btn = new Button
            {
                Style = (Style)FindResource("AR.Button.Ghost"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 2),
                Tag = device.Id,
                Background = isCurrent ? (Brush)FindResource("AR.AccentSoft") : Brushes.Transparent
            };
            btn.Click += PickDevice_Click;
            System.Windows.Automation.AutomationProperties.SetName(btn, automationPrefix + device.Name + (isCurrent ? "（当前）" : string.Empty));

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });

            var glyph = new TextBlock
            {
                Text = device.Glyph,
                Style = (Style)FindResource("AR.IconText"),
                Foreground = isCurrent ? (Brush)FindResource("AR.Accent") : (Brush)FindResource("AR.Text.Secondary")
            };
            Grid.SetColumn(glyph, 0);
            grid.Children.Add(glyph);

            var name = new TextBlock
            {
                Text = device.Name,
                FontSize = 13,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);

            var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (showDefaultBadge && device.IsDefault)
            {
                badges.Children.Add(CreateBadge("默认设备"));
            }
            else if (!device.IsOnline)
            {
                badges.Children.Add(CreateBadge(device.StateText));
            }

            Grid.SetColumn(badges, 2);
            grid.Children.Add(badges);

            var check = new TextBlock
            {
                Text = isCurrent ? "\uE73E" : string.Empty,
                FontFamily = (FontFamily)FindResource("AR.Font.Icon"),
                FontSize = 12,
                Foreground = (Brush)FindResource("AR.Accent"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(check, 3);
            grid.Children.Add(check);

            btn.Content = grid;
            PickerItemsPanel.Children.Add(btn);
        }
    }

    private Border CreateBadge(string text)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(6, 0, 0, 0),
            Background = (Brush)FindResource("AR.PanelTint"),
            Child = new TextBlock { Text = text, FontSize = 10, Foreground = (Brush)FindResource("AR.Text.Secondary") }
        };
    }

    private async void PickDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string endpointId }) return;
        if (_pickerMode == PickerModeDefaultOutput)
        {
            var outputName = _snapshot.PlaybackDevices.FirstOrDefault(d => string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase))?.Name ?? "目标设备";
            CloseOverlay();
            var switchResult = await Task.Run(() => _controller.SetDefaultPlayback(endpointId));
            if (switchResult.Success)
            {
                ShowFooterMessage($"已将系统默认输出切换为 {DeviceDisplay.ShortName(outputName)}", false, 3.0);
            }
            else
            {
                ShowFooterMessage(switchResult.Message, true, 5.0);
            }

            RefreshFromController();
            return;
        }

        if (_pickerAppKey is null) return;
        var appKey = _pickerAppKey;
        var deviceName = _snapshot.PlaybackDevices.FirstOrDefault(d => d.Id == endpointId)?.Name ?? "目标设备";
        CloseOverlay();

        var result = await Task.Run(() => _controller.SetPrimary(appKey, endpointId));
        if (result.Success)
        {
            var pending = result.Message.Contains("重新打开", StringComparison.Ordinal);
            ShowFooterMessage(result.Message, pending, pending ? 5.0 : 3.0);
        }
        else
        {
            ShowFooterMessage(result.Message, true, 5.0);
        }

        RefreshFromController();
    }

    private void CloseOverlay()
    {
        if (!_overlayOpen) return;
        CloseOverlayInternal(raiseEvent: true);
    }

    private void CloseOverlayInternal(bool raiseEvent)
    {
        _overlayOpen = false;
        _pickerAppKey = null;
        _pickerMode = PickerModeApp;
        OverlayLayer.Visibility = Visibility.Collapsed;
        PickerItemsPanel.Children.Clear();
        if (raiseEvent) OverlayChanged?.Invoke(false);
    }

    private void CloseOverlay_Click(object sender, RoutedEventArgs e) => CloseOverlay();

    private void OverlayCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OverlayLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        CloseOverlay();
    }

}
