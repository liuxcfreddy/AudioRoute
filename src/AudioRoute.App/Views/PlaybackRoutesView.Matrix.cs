using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AudioRoute.App.Controls;
using AudioRoute.App.Models;

namespace AudioRoute.App.Views;

public partial class PlaybackRoutesView
{
    private void RebuildMatrix(List<AudioAppItem> apps, List<AudioDeviceItem> devices, double deviceWidth)
    {
        _devices = devices;
        MatrixGrid.Children.Clear();
        MatrixGrid.RowDefinitions.Clear();
        MatrixGrid.ColumnDefinitions.Clear();
        _rows.Clear();

        MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SourceColumnWidth) });
        MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DefaultColumnWidth) });
        foreach (var _ in devices) MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(deviceWidth) });

        MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderHeight) });
        foreach (var _ in apps) MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });

        // Header: source column
        var sourceHeader = new Border
        {
            Background = Res("AR.HeaderTint"),
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1)
        };
        var shStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 12, 0) };
        shStack.Children.Add(new TextBlock { Text = "音源 / 输出", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Res("AR.Text.Primary") });
        shStack.Children.Add(new TextBlock { Text = "音量、静音与实时电平", FontSize = 11, Foreground = Res("AR.Text.Tertiary"), Margin = new Thickness(0, 4, 0, 0) });
        sourceHeader.Child = shStack;
        Grid.SetRow(sourceHeader, 0);
        Grid.SetColumn(sourceHeader, 0);
        MatrixGrid.Children.Add(sourceHeader);

        // Header: follow system default column
        var defaultHeader = new Border
        {
            Background = Res("AR.HeaderTint"),
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1),
            ToolTip = "「系统默认」让应用跟随 Windows 默认输出；切换顶部「系统默认输出」时，这些应用会一起改用新设备。"
                      + (string.IsNullOrWhiteSpace(_snapshot.DefaultPlaybackName) ? string.Empty : "\n当前系统默认输出：" + _snapshot.DefaultPlaybackName)
        };
        var dhStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
        var dhLine = new StackPanel { Orientation = Orientation.Horizontal };
        dhLine.Children.Add(new TextBlock
        {
            Text = "\uE72C",
            Style = (Style)FindResource("AR.IconText"),
            FontSize = 14,
            Foreground = Res("AR.Accent"),
            Margin = new Thickness(0, 0, 7, 0)
        });
        dhLine.Children.Add(new TextBlock
        {
            Text = "系统默认",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        dhStack.Children.Add(dhLine);
        dhStack.Children.Add(new TextBlock
        {
            Text = "跟随系统默认输出",
            FontSize = 11,
            Foreground = Res("AR.Text.Tertiary"),
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        defaultHeader.Child = dhStack;
        Grid.SetRow(defaultHeader, 0);
        Grid.SetColumn(defaultHeader, 1);
        MatrixGrid.Children.Add(defaultHeader);

        // Header: device columns
        for (var j = 0; j < devices.Count; j++)
        {
            var device = devices[j];
            var header = new Border
            {
                Background = Res("AR.HeaderTint"),
                BorderBrush = Res("AR.Divider"),
                BorderThickness = new Thickness(0, 0, 1, 1)
            };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock
            {
                Text = device.Glyph,
                Style = (Style)FindResource("AR.IconText"),
                FontSize = 14,
                Foreground = Res("AR.Accent"),
                Margin = new Thickness(0, 0, 5, 0)
            });
            line.Children.Add(new TextBlock
            {
                Text = DeviceDisplay.ShortName(device.Name),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = Math.Max(70, deviceWidth - 34),
                ToolTip = device.Name,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(line);
            var sub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            if (device.IsDefault)
            {
                sub.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(7, 2, 7, 2),
                    Background = Res("AR.BadgeBackground"),
                    Child = new TextBlock { Text = "默认输出", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Res("AR.Accent") }
                });
            }
            else
            {
                sub.Children.Add(new TextBlock { Text = "在线", FontSize = 11, Foreground = Res("AR.Text.Tertiary") });
            }

            if (device.IsBluetooth)
            {
                sub.Children.Add(new TextBlock { Text = " · 蓝牙", FontSize = 11, Foreground = Res("AR.Text.Tertiary"), VerticalAlignment = VerticalAlignment.Center });
            }

            stack.Children.Add(sub);
            header.Child = stack;
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, j + 2);
            MatrixGrid.Children.Add(header);
        }

        // App rows
        for (var i = 0; i < apps.Count; i++)
        {
            var row = BuildRow(apps[i], devices, i + 1, deviceWidth);
            _rows.Add(row);
            UpdateRow(row, apps[i], devices, _snapshot, forceSlider: true);
        }
    }

    private RowUi BuildRow(AudioAppItem app, List<AudioDeviceItem> devices, int gridRow, double deviceWidth)
    {
        var rowBg = Res("AR.RowTint");
        var appKey = app.Key;

        // Source cell
        var sourceBorder = new Border
        {
            Background = rowBg,
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1)
        };
        var outer = new Grid { Margin = new Thickness(14, 9, 8, 9) };
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        var iconGrid = new Grid { Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        var letterTile = new Border
        {
            CornerRadius = new CornerRadius(9),
            Background = Res("AR.TileTint"),
            Child = null
        };
        var letterText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Res("AR.Text.Primary")
        };
        letterTile.Child = letterText;
        var iconImage = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(iconImage, BitmapScalingMode.HighQuality);
        iconGrid.Children.Add(letterTile);
        iconGrid.Children.Add(iconImage);
        Grid.SetColumn(iconGrid, 0);
        outer.Children.Add(iconGrid);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameText = new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("AR.Text.Primary"),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        info.Children.Add(nameText);

        var sliderRow = new Grid { Margin = new Thickness(0, 5, 0, 0), Height = 24 };
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        var meter = new MeterBar { Height = 6, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(meter, 0);
        sliderRow.Children.Add(meter);
        var slider = new Slider
        {
            Style = (Style)FindResource("AR.Slider"),
            SmallChange = 1,
            LargeChange = 10,
            Tag = appKey
        };
        Grid.SetColumn(slider, 2);
        sliderRow.Children.Add(slider);
        var percentText = new TextBlock
        {
            FontSize = 11,
            TextAlignment = TextAlignment.Right,
            Foreground = Res("AR.Text.Secondary"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(percentText, 3);
        sliderRow.Children.Add(percentText);
        info.Children.Add(sliderRow);

        var statusRow = new Grid { Margin = new Thickness(0, 2, 0, 0), Height = 19 };
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var statusText = new TextBlock
        {
            FontSize = 11,
            Foreground = Res("AR.Text.Tertiary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(statusText, 0);
        statusRow.Children.Add(statusText);
        var clearButton = new Button
        {
            Style = (Style)FindResource("MiniLinkButtonStyle"),
            Content = "清除路由",
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        Grid.SetColumn(clearButton, 1);
        statusRow.Children.Add(clearButton);
        info.Children.Add(statusRow);

        Grid.SetColumn(info, 2);
        outer.Children.Add(info);

        var muteButton = new Button
        {
            Style = (Style)FindResource("AR.Button.Icon"),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(muteButton, $"静音：{app.DisplayName}");
        System.Windows.Automation.AutomationProperties.SetName(slider, $"音量：{app.DisplayName}");
        System.Windows.Automation.AutomationProperties.SetName(clearButton, $"清除 {app.DisplayName} 的路由");
        Grid.SetColumn(muteButton, 3);
        outer.Children.Add(muteButton);

        sourceBorder.Child = outer;
        Grid.SetRow(sourceBorder, gridRow);
        Grid.SetColumn(sourceBorder, 0);
        MatrixGrid.Children.Add(sourceBorder);

        var defaultLabel = new TextBlock { Text = string.Empty };
        var defaultButton = new Button
        {
            Style = (Style)FindResource("RouteCellButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Content = defaultLabel,
            Background = Brushes.Transparent,
            BorderBrush = Res("AR.Border"),
            BorderThickness = new Thickness(1),
            Foreground = Res("AR.Text.Secondary")
        };

        var row = new RowUi
        {
            AppKey = appKey,
            IconImage = iconImage,
            LetterTile = letterTile,
            LetterText = letterText,
            NameText = nameText,
            StatusText = statusText,
            PercentText = percentText,
            MuteButton = muteButton,
            ClearButton = clearButton,
            DefaultCellButton = defaultButton,
            DefaultCellLabel = defaultLabel,
            VolumeSlider = slider,
            Meter = meter
        };

        slider.ValueChanged += (_, e) =>
        {
            if (row.Updating) return;
            percentText.Text = $"{Math.Round(e.NewValue):0}%";
            _controller.SetAppVolume(row.AppKey, Math.Clamp(e.NewValue / 100.0, 0.0, 1.0));
        };
        muteButton.Click += (_, _) =>
        {
            var current = _controller.Snapshot.Apps.FirstOrDefault(a => string.Equals(a.Key, row.AppKey, StringComparison.OrdinalIgnoreCase));
            if (current is not null) _controller.SetAppMute(row.AppKey, !current.Muted);
        };
        clearButton.Click += async (_, _) =>
        {
            clearButton.IsEnabled = false;
            try
            {
                var result = await Task.Run(() => _controller.ClearRoute(row.AppKey));
                _transientError = result.Success ? null : result.Message;
            }
            finally
            {
                clearButton.IsEnabled = true;
                RefreshFromController();
            }
        };

        // Follow system default cell (column 1)
        var defaultBorder = new Border
        {
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1),
            Background = rowBg
        };
        defaultButton.Click += async (_, _) =>
        {
            if (row.App is null || !row.App.HasRoute) return;
            defaultButton.IsEnabled = false;
            try
            {
                var result = await Task.Run(() => _controller.ClearRoute(row.AppKey));
                _transientError = result.Success ? null : result.Message;
            }
            catch (Exception ex)
            {
                _transientError = "切换为系统默认时出错：" + ex.Message;
            }
            finally
            {
                RefreshFromController();
            }
        };
        defaultBorder.Child = defaultButton;
        Grid.SetRow(defaultBorder, gridRow);
        Grid.SetColumn(defaultBorder, 1);
        MatrixGrid.Children.Add(defaultBorder);

        // Route cells
        for (var j = 0; j < devices.Count; j++)
        {
            var device = devices[j];
            var cellBorder = new Border
            {
                BorderBrush = Res("AR.Divider"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Background = rowBg
            };
            var label = new TextBlock { Text = string.Empty };
            var button = new Button
            {
                Style = (Style)FindResource("RouteCellButtonStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Content = label,
                Background = Brushes.Transparent,
                BorderBrush = Res("AR.Border"),
                BorderThickness = new Thickness(1),
                Foreground = Res("AR.Text.Secondary")
            };
            button.Click += async (_, _) =>
            {
                if (row.App?.HasRoute == true && string.Equals(row.App.PrimaryEndpointId, device.Id, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                button.IsEnabled = false;
                try
                {
                    var result = await Task.Run(() => _controller.SetPrimary(row.AppKey, device.Id));
                    _transientError = result.Success ? null : result.Message;
                }
                catch (Exception ex)
                {
                    _transientError = "设置路由时出错：" + ex.Message;
                }
                finally
                {
                    button.IsEnabled = _controller.Snapshot.PolicyAvailable;
                    RefreshFromController();
                }
            };

            cellBorder.Child = button;
            Grid.SetRow(cellBorder, gridRow);
            Grid.SetColumn(cellBorder, j + 2);
            MatrixGrid.Children.Add(cellBorder);

            row.Cells[device.Id] = new RouteCellUi
            {
                Button = button,
                Label = label,
                DeviceId = device.Id,
                DeviceName = device.Name
            };
        }

        return row;
    }

    private void UpdateRow(RowUi row, AudioAppItem app, List<AudioDeviceItem> devices, AppSnapshot snap, bool forceSlider = false)
    {
        row.App = app;
        row.IsActive = app.IsRunning && app.IsActive;
        row.Updating = true;
        try
        {
            if (row.IconImage is not null && row.LetterTile is not null && row.LetterText is not null)
            {
                if (app.Icon is not null)
                {
                    row.IconImage.Source = app.Icon;
                    row.IconImage.Visibility = Visibility.Visible;
                    row.LetterTile.Visibility = Visibility.Collapsed;
                }
                else
                {
                    row.IconImage.Visibility = Visibility.Collapsed;
                    row.LetterTile.Visibility = Visibility.Visible;
                    row.LetterText.Text = string.IsNullOrWhiteSpace(app.DisplayName) ? "?" : app.DisplayName[..1].ToUpperInvariant();
                }
            }

            if (row.NameText is not null)
            {
                row.NameText.Text = app.DisplayName;
                row.NameText.ToolTip = app.Key + (app.IsRunning ? string.Empty : "\n（应用当前未运行，规则已保存）");
                row.NameText.Opacity = app.IsRunning ? 1.0 : 0.65;
            }

            if (row.VolumeSlider is not null)
            {
                if ((forceSlider || !row.VolumeSlider.IsMouseCaptureWithin) && Math.Abs(row.VolumeSlider.Value - app.Volume * 100.0) > 0.05)
                {
                    row.VolumeSlider.Value = Math.Round(app.Volume * 100.0);
                }

                if (row.PercentText is not null) row.PercentText.Text = $"{Math.Round(app.Volume * 100):0}%";
            }

            if (row.MuteButton is not null)
            {
                row.MuteButton.Content = app.Muted ? "\uE74F" : "\uE767";
                row.MuteButton.Foreground = app.Muted ? Res("AR.Danger") : Res("AR.Text.Secondary");
                row.MuteButton.ToolTip = app.Muted ? "取消静音" : "静音";
            }

            if (row.StatusText is not null)
            {
                if (!app.HasRoute)
                {
                    row.StatusText.Text = app.IsRunning ? "跟随系统默认输出" : "未在运行";
                    row.StatusText.Foreground = Res("AR.Text.Tertiary");
                    row.StatusText.ToolTip = "当前为「系统默认」：跟随 Windows 默认输出；点击右侧设备列的「设为主输出」可改用专用设备";
                }
                else if (app.RouteState == AudioRouteState.Routed)
                {
                    var shortTarget = DeviceDisplay.ShortName(app.PrimaryEndpointName);
                    row.StatusText.Text = app.IsRunning ? $"已定向到 {shortTarget}" : $"已保存输出：{shortTarget}";
                    row.StatusText.Foreground = app.IsRunning ? Res("AR.Text.Secondary") : Res("AR.Text.Tertiary");
                    row.StatusText.ToolTip = app.RouteStatusText + (string.IsNullOrWhiteSpace(app.PrimaryEndpointName) ? string.Empty : "\n目标：" + app.PrimaryEndpointName);
                }
                else if (app.RouteState == AudioRouteState.PendingActivation)
                {
                    row.StatusText.Text = "已设为默认输出；重新打开应用声音后生效";
                    row.StatusText.Foreground = Res("AR.Warning");
                    row.StatusText.ToolTip = app.RouteStatusText + "\n已保存的默认输出会在应用下一次打开音频流时应用；无需再次点击。";
                }
                else
                {
                    row.StatusText.Text = app.RouteState switch
                    {
                        AudioRouteState.Fallback => $"已回退到默认输出（原目标：{app.PrimaryEndpointName}）",
                        AudioRouteState.TargetMissing => $"目标不可用：{app.PrimaryEndpointName}",
                        AudioRouteState.Manual => "需要手动选择输出（点击查看说明）",
                        _ => app.RouteStatusText
                    };
                    row.StatusText.Foreground = Res("AR.Warning");
                    row.StatusText.ToolTip = app.RouteStatusText + "\n点击右侧其它输出可重新指定；无法自动改道时请用系统音量合成器。";
                }
            }

            if (row.ClearButton is not null)
            {
                row.ClearButton.Visibility = app.HasRoute ? Visibility.Visible : Visibility.Collapsed;
                row.ClearButton.ToolTip = "让应用恢复跟随 Windows 默认输出（等同于选择「系统默认」）";
            }

            if (row.DefaultCellButton is not null && row.DefaultCellLabel is not null)
            {
                if (!app.HasRoute)
                {
                    var defaultName = _snapshot.DefaultPlaybackName ?? "未检测到默认输出";
                    row.DefaultCellButton.Style = (Style)FindResource("ActiveRouteCellStyle");
                    row.DefaultCellButton.Background = Res("AR.AccentGradient");
                    row.DefaultCellButton.Foreground = Res("AR.Text.OnAccent");
                    row.DefaultCellButton.BorderThickness = new Thickness(0);
                    row.DefaultCellButton.FontWeight = FontWeights.SemiBold;
                    row.DefaultCellLabel.Text = "✓  系统默认";
                    row.DefaultCellButton.IsEnabled = true;
                    row.DefaultCellButton.Cursor = Cursors.Arrow;
                    row.DefaultCellButton.ToolTip = $"{app.DisplayName} 当前跟随系统默认输出：{defaultName}\n切换顶部「系统默认输出」后，此应用会一起改用新设备。";
                    System.Windows.Automation.AutomationProperties.SetName(row.DefaultCellButton, $"{app.DisplayName} 当前为系统默认输出");
                }
                else
                {
                    row.DefaultCellButton.Style = (Style)FindResource("RouteCellButtonStyle");
                    row.DefaultCellButton.Background = Brushes.Transparent;
                    row.DefaultCellButton.Foreground = Res("AR.Text.Secondary");
                    row.DefaultCellButton.BorderThickness = new Thickness(1);
                    row.DefaultCellButton.FontWeight = FontWeights.Normal;
                    row.DefaultCellLabel.Text = "＋  设为系统默认";
                    row.DefaultCellButton.IsEnabled = true;
                    row.DefaultCellButton.Cursor = Cursors.Hand;
                    row.DefaultCellButton.ToolTip = $"让 {app.DisplayName} 跟随 Windows 系统默认输出\n（清除为它单独指定的输出设备；当前系统默认：{_snapshot.DefaultPlaybackName ?? "无"}）";
                    System.Windows.Automation.AutomationProperties.SetName(row.DefaultCellButton, $"将 {app.DisplayName} 设为跟随系统默认输出");
                }
            }

            foreach (var cell in row.Cells.Values)
            {
                var deviceOnline = devices.Any(d => string.Equals(d.Id, cell.DeviceId, StringComparison.OrdinalIgnoreCase));
                var isPrimary = app.HasRoute && string.Equals(app.PrimaryEndpointId, cell.DeviceId, StringComparison.OrdinalIgnoreCase);
                if (isPrimary)
                {
                    cell.Button.Style = (Style)FindResource("ActiveRouteCellStyle");
                    cell.Button.Background = Res("AR.AccentGradient");
                    cell.Button.Foreground = Res("AR.Text.OnAccent");
                    cell.Button.BorderThickness = new Thickness(0);
                    cell.Button.FontWeight = FontWeights.SemiBold;
                    cell.Label.Text = "✓  主输出";
                    cell.Button.IsEnabled = true;
                    cell.Button.ToolTip = $"{app.DisplayName} 的主输出：{cell.DeviceName}\n{app.RouteStatusText}\n如需跟随系统默认，请点击「系统默认」列或「清除路由」。";
                    cell.Button.Cursor = Cursors.Arrow;
                    System.Windows.Automation.AutomationProperties.SetName(cell.Button, $"{app.DisplayName} 的主输出：{cell.DeviceName}");
                }
                else
                {
                    cell.Button.Style = (Style)FindResource("RouteCellButtonStyle");
                    cell.Button.Background = Brushes.Transparent;
                    cell.Button.Foreground = Res("AR.Text.Secondary");
                    cell.Button.BorderThickness = new Thickness(1);
                    cell.Button.FontWeight = FontWeights.Normal;
                    cell.Label.Text = "＋  设为主输出";
                    cell.Button.IsEnabled = snap.PolicyAvailable && deviceOnline;
                    cell.Button.ToolTip = snap.PolicyAvailable
                        ? $"把 {app.DisplayName} 的输出设为：{cell.DeviceName}"
                        : "按应用改道接口不可用，请打开系统音量合成器手动设置";
                    cell.Button.Cursor = Cursors.Hand;
                    System.Windows.Automation.AutomationProperties.SetName(cell.Button, $"将 {app.DisplayName} 的输出设为：{cell.DeviceName}");
                }
            }
        }
        finally
        {
            row.Updating = false;
        }
    }

    private void UpdateMeters()
    {
        if (!IsVisible) return;
        foreach (var row in _rows)
        {
            if (row.Meter is null) continue;
            var peak = _controller.GetPeak(row.AppKey);
            row.SmoothedPeak = peak >= row.SmoothedPeak ? peak : Math.Max(peak, row.SmoothedPeak * 0.84);
            if (row.SmoothedPeak < 0.0005) row.SmoothedPeak = 0;
            row.Meter.SetMeter(row.SmoothedPeak, row.IsActive && !(row.App?.Muted ?? false));
        }
    }

}
