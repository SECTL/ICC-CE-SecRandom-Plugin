using Ink_Canvas.Controls;
using Ink_Canvas.Plugins;
using SecRandom.Integration;
using SecRandom.Integration.Client;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace SecRandomQuickDrawPlugin;

[PluginEntrance]
public sealed class QuickDrawPlugin : PluginBase
{
    private const string Label = "闪抽";
    private const string Title = "SecRandom 闪抽";
    private const string FilledFlashIconPath = "M14 1 4 14h7l-2 9 11-14h-7l1-8Z";
    private const FlashIconVariant ActiveFlashIconVariant = FlashIconVariant.Hollow;
    private static readonly Geometry FilledFlashGeometry = Geometry.Parse(FilledFlashIconPath);
    private static readonly Geometry HollowFlashGeometry = CreateHollowFlashGeometry(FilledFlashGeometry);
    private static readonly Geometry FlashGeometry = ActiveFlashIconVariant == FlashIconVariant.Hollow
        ? HollowFlashGeometry
        : FilledFlashGeometry;
    private static readonly string FlashIcon = FlashGeometry.ToString(CultureInfo.InvariantCulture);
    private readonly AutomationClient _client = new();
    private readonly CancellationTokenSource _unload = new();
    private readonly List<WeakReference<FrameworkElement>> _buttons = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _drawing;
    private bool _checking;
    private string _restriction = "正在检查 SecRandom 状态。";
    private int _generation;

    private enum FlashIconVariant
    {
        Hollow,
        Filled
    }

    static QuickDrawPlugin()
    {
        FilledFlashGeometry.Freeze();
        HollowFlashGeometry.Freeze();
        FlashGeometry.Freeze();
    }

    private static Geometry CreateHollowFlashGeometry(Geometry filledGeometry)
    {
        var outlinePen = new Pen(Brushes.White, 1.4) { LineJoin = PenLineJoin.Round };
        return filledGeometry.GetWidenedPathGeometry(outlinePen);
    }

    public override void Initialize(IPluginHost host)
    {
        base.Initialize(host);

        var floating = CreateToolbarItem("com.secrandom.inkcanvas.quickdraw.floating", PluginToolbarSurface.Floating,
            "builtin.randomDraw", "builtin.singleDraw", "builtin.quickDrawFloatingButton");
        floating.ApplyOrientation = (view, orientation) =>
            ((ToolbarImageButton)view).ApplyOrientation(orientation == Orientation.Vertical);
        host.RegisterToolbarItem(floating);
        host.RegisterToolbarItem(CreateToolbarItem("com.secrandom.inkcanvas.quickdraw.board", PluginToolbarSurface.Whiteboard,
            "board.randomDraw", "board.singleDraw"));
        _timer.Tick += CheckStatus;
        _timer.Start();
        CheckStatus(this, EventArgs.Empty);
        host.Log("SecRandom 闪抽已注册。");
    }

    public override void Shutdown()
    {
        if (_unload.IsCancellationRequested) return;
        _timer.Stop();
        _timer.Tick -= CheckStatus;
        _buttons.Clear();
        _unload.Cancel();
        _unload.Dispose();
        base.Shutdown();
    }

    private PluginToolbarItemInfo CreateToolbarItem(string id, PluginToolbarSurface surface, params string[] replacedIds)
    {
        var item = new PluginToolbarItemInfo
        {
            Id = id,
            Surface = surface,
            DisplayName = Title,
            Description = "使用 SecRandom 当前名单和设置发起一次闪抽。",
            IconGeometry = FlashIcon,
            ViewFactory = surface == PluginToolbarSurface.Floating ? CreateToolbarButton : CreateBoardButton,
#if TOOLBAR_REPLACEMENTS
            AutoAddToActiveConfig = false,
            ReplacementViewFactory = surface => surface switch
            {
                PluginToolbarReplacementSurface.ToolsMenu => CreateMenuButton(),
                PluginToolbarReplacementSurface.CollapsedQuickPanel => CreateQuickPanelButton(),
                PluginToolbarReplacementSurface.FloatingQuickDrawButton => CreateFloatingButton(),
                _ => null
            }
#else
            AutoAddToActiveConfig = true
#endif
        };
#if TOOLBAR_REPLACEMENTS
        item.ReplacesBuiltinItemIds.AddRange(replacedIds);
#endif
        return item;
    }

    private FrameworkElement CreateToolbarButton()
    {
        var button = new ToolbarImageButton { Label = Label };
        button.Icon.Geometry = FlashGeometry;
        button.ButtonMouseUp += async (_, _) => await DrawAsync();
        return Track(button);
    }

    private FrameworkElement CreateBoardButton()
    {
        var button = new BoardToolbarButton { Label = Label, IconGeometry = FlashIcon };
        button.ButtonMouseUp += async (_, _) => await DrawAsync();
        return Track(button);
    }

#if TOOLBAR_REPLACEMENTS
    private FrameworkElement CreateMenuButton()
    {
        var button = new ToolMenuButton { Label = Label, IconGeometry = FlashIcon };
        button.ButtonMouseUp += async (_, _) => await DrawAsync();
        return Track(button);
    }

    private FrameworkElement CreateQuickPanelButton()
    {
        var button = new QuickPanelButton { Label = Label };
        button.SetResourceReference(Control.ForegroundProperty, "FloatBarForeground");
        var drawing = new GeometryDrawing { Geometry = FlashGeometry };
        BindingOperations.SetBinding(drawing, GeometryDrawing.BrushProperty,
            new Binding(nameof(Control.Foreground)) { Source = button });
        button.IconSource = new DrawingImage(drawing);
        button.ButtonMouseUp += async (_, _) => await DrawAsync();
        return Track(button);
    }

    private FrameworkElement CreateFloatingButton()
    {
        var surface = new Border
        {
            Width = 65,
            Height = 45,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                Direction = 315,
                ShadowDepth = 3,
                Opacity = 0.3,
                BlurRadius = 5
            }
        };
        surface.SetResourceReference(Border.BackgroundProperty, "QuickDrawFloatingButtonBackground");
        surface.SetResourceReference(Border.BorderBrushProperty, "QuickDrawFloatingButtonBorderBrush");

        var layout = new Grid { Width = 65, Height = 45 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dragHandle = new Grid { Height = 14, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        dragHandle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        dragHandle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
        dragHandle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        dragHandle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
        dragHandle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var row in new[] { 0, 2, 4 })
        {
            var line = new Border
            {
                Width = 10,
                Height = 2,
                CornerRadius = new CornerRadius(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = 0.8
            };
            line.SetResourceReference(Border.BackgroundProperty, "QuickDrawFloatingButtonIconForeground");
            Grid.SetRow(line, row);
            dragHandle.Children.Add(line);
        }

        var dragArea = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Child = dragHandle };
        Grid.SetColumn(dragArea, 0);
        layout.Children.Add(dragArea);

        var divider = new Rectangle
        {
            Width = 1,
            Fill = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
            Margin = new Thickness(0, 8, 0, 8)
        };
        Grid.SetColumn(divider, 1);
        layout.Children.Add(divider);

        var button = new Button
        {
            Padding = new Thickness(0),
            Content = new Path { Data = FlashGeometry, Width = 20, Height = 20, Stretch = Stretch.Uniform },
            Cursor = Cursors.Hand,
            ToolTip = Title,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Focusable = false,
            FocusVisualStyle = null,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var icon = (Path)button.Content;
        icon.SetResourceReference(Shape.FillProperty, "QuickDrawFloatingButtonIconForeground");
        button.Click += async (_, _) => await DrawAsync();

        Grid.SetColumn(button, 2);
        layout.Children.Add(button);
        surface.Child = layout;
        Track(button);
        return surface;
    }
#endif

    private FrameworkElement Track(FrameworkElement button)
    {
        _buttons.Add(new WeakReference<FrameworkElement>(button));
        ToolTipService.SetShowOnDisabled(button, true);
        RefreshButtons();
        return button;
    }

    private void RefreshButtons()
    {
        _buttons.RemoveAll(reference => !reference.TryGetTarget(out _));
        foreach (var reference in _buttons)
        {
            if (!reference.TryGetTarget(out var button)) continue;
            button.IsEnabled = !_drawing && _restriction == null;
            button.Opacity = button.IsEnabled ? 1 : 0.45;
            button.ToolTip = _restriction ?? (_drawing ? "正在闪抽" : Title);
        }
    }

    private async void CheckStatus(object sender, EventArgs args)
    {
        if (_drawing || _checking || _unload.IsCancellationRequested) return;
        _checking = true;
        var generation = _generation;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_unload.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        string reason = null;
        try
        {
            var state = await _client.GetIntegrationStatusAsync(timeout.Token);
            if (state.TryGetProperty("quickDraw", out var quick) && quick.TryGetProperty("enabled", out var enabled)
                && !enabled.GetBoolean())
                reason = quick.TryGetProperty("message", out var message) && !string.IsNullOrWhiteSpace(message.GetString())
                    ? message.GetString() : "当前已禁用闪抽。";
        }
        catch (AutomationException ex) { reason = ex.Error.Message; }
        catch (Exception) { reason = "请启动 SecRandom 并启用自动化 IPC。"; }
        finally { _checking = false; }
        if (_unload.IsCancellationRequested || generation != _generation) return;
        _restriction = reason;
        _timer.Interval = TimeSpan.FromSeconds(reason == null ? 15 : 5);
        RefreshButtons();
    }

    private async Task DrawAsync()
    {
        if (_drawing || _restriction != null || _unload.IsCancellationRequested)
            return;

        ++_generation;
        _drawing = true;
        RefreshButtons();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_unload.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            var result = await _client.DrawAsync(
                DrawChannel.Quick,
                cancellationToken: timeout.Token);
            var actualCount = result.ValueKind == JsonValueKind.Object
                              && result.TryGetProperty("count", out var countElement)
                              && countElement.TryGetInt32(out var drawnCount)
                ? drawnCount
                : 1;
            Host?.Log($"SecRandom 闪抽完成（{actualCount} 人）。");
        }
        catch (OperationCanceledException) when (_unload.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException ex)
        {
            ReportFailure("等待闪抽结果超时。请先查看 SecRandom 的抽取结果或历史记录。", ex);
        }
        catch (TimeoutException ex)
        {
            ReportFailure("无法连接 SecRandom。请确认它已启动、与 ICC-CE 使用同一 Windows 用户运行，并已启用自动化 IPC。", ex);
        }
        catch (AutomationException ex)
        {
            var message = ex.Code switch
            {
                "ipc_disabled" => "请在 SecRandom 的基础设置中启用自动化 IPC。",
                "invalid_state" when ex.Error.Message == "no_candidate" => "当前闪抽名单没有可抽取的候选人。",
                _ => ex.Error.Message
            };
            if (ex.Code is "feature_disabled" or "ipc_disabled" or "oobe_required")
            {
                _restriction = message;
                _timer.Interval = TimeSpan.FromSeconds(5);
            }
            ReportFailure(message, ex);
        }
        catch (Exception ex)
        {
            ReportFailure("闪抽请求失败。请查看 ICC-CE 插件日志。", ex);
        }
        finally
        {
            _drawing = false;
            RefreshButtons();
        }
    }

    private void ReportFailure(string message, Exception exception)
    {
        if (_unload.IsCancellationRequested)
            return;

        Host?.LogError("SecRandom 闪抽失败。", exception);
        MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
