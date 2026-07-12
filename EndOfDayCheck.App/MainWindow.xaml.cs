using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Interop;
using EndOfDayCheck.App.ViewModels;
using FormsScreen = System.Windows.Forms.Screen;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace EndOfDayCheck.App;

public partial class MainWindow : Window
{
    private const int WindowPadding = 8;
    private const int DefaultRightOffset = 24;
    private const int DefaultTopOffset = 72;
    private const int ResizeLeft = 1;
    private const int ResizeRight = 2;
    private const int ResizeTop = 3;
    private const int ResizeTopLeft = 4;
    private const int ResizeTopRight = 5;
    private const int ResizeBottom = 6;
    private const int ResizeBottomLeft = 7;
    private const int ResizeBottomRight = 8;
    private const int WmSysCommand = 0x0112;
    private const int ScSize = 0xF000;

    private readonly DispatcherTimer _boundsSaveTimer;
    private bool _hasAppliedInitialPlacement;

    public MainWindow()
    {
        InitializeComponent();

        _boundsSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };

        _boundsSaveTimer.Tick += BoundsSaveTimer_Tick;

        Loaded += MainWindow_Loaded;
        LocationChanged += MainWindow_BoundsChanged;
        SizeChanged += MainWindow_BoundsChanged;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_hasAppliedInitialPlacement)
        {
            return;
        }

        _hasAppliedInitialPlacement = true;

        ApplyInitialBounds();
    }

    private void MainWindow_BoundsChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded || !IsVisible || !_hasAppliedInitialPlacement)
        {
            return;
        }

        _boundsSaveTimer.Stop();
        _boundsSaveTimer.Start();
    }

    private void BoundsSaveTimer_Tick(object? sender, EventArgs e)
    {
        _boundsSaveTimer.Stop();
        CoerceWindowBoundsToWorkArea();

        if (DataContext is MainViewModel viewModel
            && Width > 0
            && Height > 0)
        {
            viewModel.RecordWindowBounds(Left, Top, Width, Height);
        }
    }

    private void ApplyInitialBounds()
    {
        var defaultWidth = Width;
        var defaultHeight = Height;
        var workArea = GetCurrentWorkArea();

        var targetWidth = defaultWidth;
        var targetHeight = defaultHeight;
        var hasSavedPosition = false;
        var savedLeft = 0d;
        var savedTop = 0d;

        if (DataContext is MainViewModel viewModel)
        {
            hasSavedPosition = viewModel.TryGetSavedWindowPosition(out savedLeft, out savedTop);
            if (viewModel.TryGetSavedWindowSize(out var savedWidth, out var savedHeight))
            {
                targetWidth = savedWidth;
                targetHeight = savedHeight;
            }
        }

        if (hasSavedPosition)
        {
            workArea = GetWorkAreaForBounds(savedLeft, savedTop, targetWidth, targetHeight);
        }

        RefreshMaximumWindowSize(workArea);

        targetWidth = ClampDimension(targetWidth, MinWidth, MaxWidth);
        targetHeight = ClampDimension(targetHeight, MinHeight, MaxHeight);

        Width = targetWidth;
        Height = targetHeight;

        if (hasSavedPosition)
        {
            Left = ClampCoordinate(savedLeft, workArea.Left + WindowPadding, workArea.Right - targetWidth - WindowPadding);
            Top = ClampCoordinate(savedTop, workArea.Top + WindowPadding, workArea.Bottom - targetHeight - WindowPadding);
        }
        else
        {
            Left = Math.Max(workArea.Left + WindowPadding, workArea.Right - targetWidth - DefaultRightOffset);
            Top = workArea.Top + DefaultTopOffset;
        }

        CoerceWindowBoundsToWorkArea();
    }

    private void CoerceWindowBoundsToWorkArea()
    {
        var workArea = GetCurrentWorkArea();
        RefreshMaximumWindowSize(workArea);

        var targetWidth = ClampDimension(Width, MinWidth, MaxWidth);
        var targetHeight = ClampDimension(Height, MinHeight, MaxHeight);

        if (Math.Abs(Width - targetWidth) > 0.5)
        {
            Width = targetWidth;
        }

        if (Math.Abs(Height - targetHeight) > 0.5)
        {
            Height = targetHeight;
        }

        Left = ClampCoordinate(Left, workArea.Left + WindowPadding, workArea.Right - targetWidth - WindowPadding);
        Top = ClampCoordinate(Top, workArea.Top + WindowPadding, workArea.Bottom - targetHeight - WindowPadding);
    }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void EditableTitleTextBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true || sender is not WpfTextBox textBox)
        {
            return;
        }

        _ = textBox.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!textBox.IsVisible)
            {
                return;
            }

            textBox.Focus();
            Keyboard.Focus(textBox);
            textBox.SelectAll();
        }), DispatcherPriority.Input);
    }

    private void EditableTitleTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is WpfTextBox { DataContext: ChecklistItemViewModel item } && item.IsEditing)
        {
            item.SaveEditCommand.Execute(null);
        }
    }

    private void EditableTitleTextBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not WpfTextBox { DataContext: ChecklistItemViewModel item } || !item.IsEditing)
        {
            return;
        }

        if (e.Key == Key.Return)
        {
            e.Handled = true;
            item.SaveEditCommand.Execute(null);
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            item.CancelEditCommand.Execute(null);
        }
    }

    private void ResizeGrip_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed
            || sender is not FrameworkElement { Tag: string edgeTag })
        {
            return;
        }

        var direction = edgeTag switch
        {
            "Left" => ResizeLeft,
            "Right" => ResizeRight,
            "Top" => ResizeTop,
            "TopLeft" => ResizeTopLeft,
            "TopRight" => ResizeTopRight,
            "Bottom" => ResizeBottom,
            "BottomLeft" => ResizeBottomLeft,
            "BottomRight" => ResizeBottomRight,
            _ => 0
        };

        if (direction == 0)
        {
            return;
        }

        BeginResize(direction);
        e.Handled = true;
    }

    private void BeginResize(int direction)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        RefreshMaximumWindowSize(GetCurrentWorkArea());
        ReleaseCapture();
        SendMessage(handle, WmSysCommand, (IntPtr)(ScSize + direction), IntPtr.Zero);
    }

    private void RefreshMaximumWindowSize(Rect workArea)
    {
        MaxWidth = Math.Max(MinWidth, workArea.Width - (WindowPadding * 2));
        MaxHeight = Math.Max(MinHeight, workArea.Height - (WindowPadding * 2));
    }

    private Rect GetCurrentWorkArea()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            return ToRect(FormsScreen.FromHandle(handle).WorkingArea);
        }

        return GetWorkAreaForBounds(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
    }

    private static Rect GetWorkAreaForBounds(double left, double top, double width, double height)
    {
        var safeLeft = double.IsFinite(left) ? left : 0d;
        var safeTop = double.IsFinite(top) ? top : 0d;
        var safeWidth = Math.Max(1d, double.IsFinite(width) ? width : 1d);
        var safeHeight = Math.Max(1d, double.IsFinite(height) ? height : 1d);

        var bounds = new Rectangle(
            (int)Math.Round(safeLeft),
            (int)Math.Round(safeTop),
            Math.Max(1, (int)Math.Round(safeWidth)),
            Math.Max(1, (int)Math.Round(safeHeight)));

        return ToRect(FormsScreen.FromRectangle(bounds).WorkingArea);
    }

    private static Rect ToRect(Rectangle rectangle)
    {
        return new Rect(rectangle.Left, rectangle.Top, rectangle.Width, rectangle.Height);
    }

    private static double ClampDimension(double value, double minimum, double maximum)
    {
        return maximum < minimum ? minimum : Math.Clamp(value, minimum, maximum);
    }

    private static double ClampCoordinate(double value, double minimum, double maximum)
    {
        return maximum < minimum ? minimum : Math.Clamp(value, minimum, maximum);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);
}
