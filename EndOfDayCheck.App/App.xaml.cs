using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using EndOfDayCheck.App.Infrastructure;
using EndOfDayCheck.App.ViewModels;
using EndOfDayCheck.Core.Services;
using Forms = System.Windows.Forms;

namespace EndOfDayCheck.App;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Local\EndOfDayCheck.Singleton";
    private const string ActivationEventName = @"Local\EndOfDayCheck.Activate";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _activationEvent;
    private RegisteredWaitHandle? _activationHandle;
    private Forms.NotifyIcon? _notifyIcon;
    private Icon? _notifyIconAsset;
    private DispatcherTimer? _midnightTimer;
    private MainWindow? _mainWindow;
    private SettingsWindow? _settingsWindow;
    private MainViewModel? _mainViewModel;
    private bool _isShuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (!EnsureSingleInstance())
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);

        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EndOfDayCheck");

        var bundledHolidayCalendarPath = Path.Combine(AppContext.BaseDirectory, "Data", "holiday-calendar.json");
        var holidayCalendarService = new HolidayCalendarService();
        var checklistStateCoordinator = new ChecklistStateCoordinator(holidayCalendarService);
        var repository = new FileBackedAppRepository(
            new AppFileLayout(dataDirectory),
            checklistStateCoordinator,
            bundledHolidayCalendarPath);

        _mainViewModel = new MainViewModel(
            repository,
            checklistStateCoordinator,
            holidayCalendarService,
            new SystemClock(),
            new AutostartService());

        _mainViewModel.HideWindowRequested += (_, _) => HideMainWindow();
        _mainViewModel.SettingsRequested += (_, _) => ShowSettingsWindow();
        _mainViewModel.NotificationRequested += OnNotificationRequested;

        _mainWindow = new MainWindow
        {
            DataContext = _mainViewModel
        };

        _mainWindow.Closing += MainWindow_Closing;
        MainWindow = _mainWindow;

        CreateNotifyIcon();
        StartMidnightTimer();

        _mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _isShuttingDown = true;

        if (_midnightTimer is not null)
        {
            _midnightTimer.Stop();
        }

        if (_settingsWindow is not null)
        {
            _settingsWindow.Close();
            _settingsWindow = null;
        }

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _notifyIconAsset?.Dispose();
        _notifyIconAsset = null;

        _activationHandle?.Unregister(null);
        _activationEvent?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();

        base.OnExit(e);
    }

    private bool EnsureSingleInstance()
    {
        _singleInstanceMutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        _activationEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivationEventName);

        if (!createdNew)
        {
            try
            {
                _activationEvent.Set();
            }
            catch
            {
                // Ignore activation failures and simply exit the second instance.
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            return false;
        }

        _activationHandle = ThreadPool.RegisterWaitForSingleObject(
            _activationEvent,
            static (state, _) =>
            {
                if (state is App app)
                {
                    app.Dispatcher.Invoke(app.ShowMainWindow);
                }
            },
            this,
            Timeout.Infinite,
            executeOnlyOnce: false);

        return true;
    }

    private void CreateNotifyIcon()
    {
        _notifyIconAsset ??= CreateFlatTrayIcon();

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "End-of-Day Check",
            Icon = _notifyIconAsset,
            Visible = true
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("显示 / 隐藏", null, (_, _) => ToggleMainWindowVisibility());
        menu.Items.Add("打开设置", null, (_, _) => ShowSettingsWindow());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => ExitApplication());

        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.DoubleClick += (_, _) => ToggleMainWindowVisibility();
    }

    private void StartMidnightTimer()
    {
        _midnightTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(1)
        };

        _midnightTimer.Tick += (_, _) => _mainViewModel?.RefreshForCurrentTime();
        _midnightTimer.Start();
    }

    private void OnNotificationRequested(object? sender, NotificationRequestedEventArgs e)
    {
        _notifyIcon?.ShowBalloonTip(2500, e.Title, e.Message, Forms.ToolTipIcon.Info);
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isShuttingDown)
        {
            return;
        }

        e.Cancel = true;
        HideMainWindow();
    }

    private void ToggleMainWindowVisibility()
    {
        if (_mainWindow?.IsVisible == true)
        {
            HideMainWindow();
        }
        else
        {
            ShowMainWindow();
        }
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = _mainViewModel?.AlwaysOnTop ?? true;
    }

    private void HideMainWindow()
    {
        _mainWindow?.Hide();
    }

    private void ShowSettingsWindow()
    {
        if (_mainViewModel is null)
        {
            return;
        }

        if (_settingsWindow is not null)
        {
            if (!_settingsWindow.IsVisible)
            {
                _settingsWindow.Show();
            }

            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow
        {
            DataContext = _mainViewModel,
            Owner = _mainWindow
        };

        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ExitApplication()
    {
        _isShuttingDown = true;
        Shutdown();
    }

    private static Icon CreateFlatTrayIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Color.Transparent);

        using var shadowBrush = new SolidBrush(Color.FromArgb(28, 15, 23, 42));
        graphics.FillEllipse(shadowBrush, 5, 6, 22, 22);

        using var backgroundPath = CreateRoundedRectanglePath(new RectangleF(4, 4, 22, 22), 8f);
        using var backgroundBrush = new SolidBrush(Color.FromArgb(15, 23, 42));
        graphics.FillPath(backgroundBrush, backgroundPath);

        using var accentBrush = new SolidBrush(Color.FromArgb(96, 165, 250));
        graphics.FillEllipse(accentBrush, 18, 5, 6, 6);

        using var checkPen = new Pen(Color.White, 3f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        graphics.DrawLines(
            checkPen,
            [
                new PointF(9.2f, 16.8f),
                new PointF(13.5f, 20.8f),
                new PointF(21.8f, 11.4f)
            ]);

        var iconHandle = bitmap.GetHicon();
        try
        {
            using var temporaryIcon = Icon.FromHandle(iconHandle);
            return (Icon)temporaryIcon.Clone();
        }
        finally
        {
            DestroyIcon(iconHandle);
        }
    }

    private static GraphicsPath CreateRoundedRectanglePath(RectangleF bounds, float radius)
    {
        var diameter = radius * 2f;
        var path = new GraphicsPath();

        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();

        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}
