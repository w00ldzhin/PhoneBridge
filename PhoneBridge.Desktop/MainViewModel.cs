using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using PhoneBridge.Core;

namespace PhoneBridge.Desktop;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IDeviceController _controller;
    private readonly QrPairingServer _qrServer;
    private readonly CancellationTokenSource _cts = new();
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _previewTimer;

    private ObservableCollection<AndroidDevice> _devices = [];
    private AndroidDevice? _selectedDevice;
    private byte[]? _currentScreen;
    private string _status = "Ready";
    private bool _isPreviewRunning;

    public IDeviceController Controller => _controller;

    public MainViewModel() : this(new AdbDeviceController(new AdbProcessRunner()))
    {
    }

    public MainViewModel(IDeviceController controller)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _qrServer = new QrPairingServer(_controller);

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _refreshTimer.Tick += async (_, _) => await LoadDevicesAsync().ConfigureAwait(false);

        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _previewTimer.Tick += async (_, _) => await CapturePreviewAsync().ConfigureAwait(false);

        RefreshCommand = new AsyncRelayCommand(LoadDevicesAsync);
        ConnectCommand = new AsyncRelayCommand(ConnectAsync, () => SelectedDevice is not null);
        DisconnectCommand = new AsyncRelayCommand(DisconnectAsync, () => SelectedDevice is not null);
        PairWirelessCommand = new AsyncRelayCommand(PairWirelessAsync);
        SendTextUnicodeCommand = new AsyncRelayCommand(SendTextUnicodeAsync, () => SelectedDevice is not null);
        ShowDeviceInfoCommand = new AsyncRelayCommand(ShowDeviceInfoAsync, () => SelectedDevice is not null);
        CopyMcpConfigCommand = new RelayCommand(CopyMcpConfig);

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SelectedDevice))
            {
                ConnectCommand.NotifyCanExecuteChanged();
                DisconnectCommand.NotifyCanExecuteChanged();
                SendTextUnicodeCommand.NotifyCanExecuteChanged();
                ShowDeviceInfoCommand.NotifyCanExecuteChanged();
            }
        };
    }

    public ObservableCollection<AndroidDevice> Devices
    {
        get => _devices;
        private set => SetField(ref _devices, value);
    }

    public AndroidDevice? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (SetField(ref _selectedDevice, value))
            {
                ConnectCommand.NotifyCanExecuteChanged();
                DisconnectCommand.NotifyCanExecuteChanged();
                SendTextUnicodeCommand.NotifyCanExecuteChanged();
                ShowDeviceInfoCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public byte[]? CurrentScreen
    {
        get => _currentScreen;
        private set => SetField(ref _currentScreen, value);
    }

    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    public bool IsPreviewRunning
    {
        get => _isPreviewRunning;
        private set => SetField(ref _isPreviewRunning, value);
    }

    public ICommand RefreshCommand { get; }
    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand PairWirelessCommand { get; }
    public ICommand SendTextUnicodeCommand { get; }
    public ICommand ShowDeviceInfoCommand { get; }
    public ICommand CopyMcpConfigCommand { get; }

    public async Task InitializeAsync()
    {
        await LoadDevicesAsync().ConfigureAwait(false);
        _refreshTimer.Start();
    }

    private async Task LoadDevicesAsync()
    {
        try
        {
            Status = "Loading devices...";
            var devices = await _controller.GetDevicesAsync(_cts.Token).ConfigureAwait(false);
            Devices = new ObservableCollection<AndroidDevice>(devices);

            if (SelectedDevice is not null && !Devices.Contains(SelectedDevice))
            {
                SelectedDevice = null;
            }

            Status = devices.Count == 0 ? "No devices found" : $"Found {devices.Count} device(s)";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Status = $"Error: {ex.Message}";
        }
    }

    private async Task ConnectAsync()
    {
        if (SelectedDevice is null) return;

        try
        {
            Status = $"Connecting to {SelectedDevice.Serial}...";
            var screen = await _controller.CaptureScreenAsync(SelectedDevice.Serial, _cts.Token).ConfigureAwait(false);
            CurrentScreen = screen;
            _previewTimer.Start();
            IsPreviewRunning = true;
            Status = $"Connected to {SelectedDevice.Serial}";
        }
        catch (Exception ex)
        {
            Status = $"Connect failed: {ex.Message}";
        }
    }

    private async Task DisconnectAsync()
    {
        CurrentScreen = null;
        StopPreview();
        Status = "Disconnected";
    }

    private async Task PairWirelessAsync()
    {
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        _qrServer.OnStatusChanged += status => dispatcher.Invoke(() => Status = status);
        _qrServer.OnPaired += () => dispatcher.Invoke(() => 
        {
            Status = "Paired and connected successfully!";
        });

        await _qrServer.StartAsync(_cts.Token).ConfigureAwait(false);

        var pairWindow = new PairWindow(_qrServer, _cts.Token)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };

        var result = pairWindow.ShowDialog();
        if (result == true)
        {
            await LoadDevicesAsync().ConfigureAwait(false);
            Status = "Paired and connected successfully!";
        }
    }

    private async Task SendTextUnicodeAsync()
    {
        if (SelectedDevice is null) return;

        var dialog = new System.Windows.Window
        {
            Title = "Send Text (Unicode)",
            Width = 400,
            Height = 200,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Owner = System.Windows.Application.Current.MainWindow,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            Content = new System.Windows.Controls.StackPanel
            {
                Margin = new System.Windows.Thickness(15),
                Children =
                {
                    new System.Windows.Controls.TextBlock { Text = "Enter text to send (supports Unicode/Russian/Emoji):", Margin = new System.Windows.Thickness(0,0,0,5) },
                    new System.Windows.Controls.TextBox { Name = "TextBox", AcceptsReturn = true, TextWrapping = System.Windows.TextWrapping.Wrap, Height = 80, Margin = new System.Windows.Thickness(0,0,0,10), VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto },
                    new System.Windows.Controls.Button
                    {
                        Content = "Send",
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                        Padding = new System.Windows.Thickness(20, 5, 20, 5)
                    }
                }
            }
        };

        var button = ((System.Windows.Controls.StackPanel)dialog.Content).Children.OfType<System.Windows.Controls.Button>().First();
        var textBox = ((System.Windows.Controls.StackPanel)dialog.Content).Children.OfType<System.Windows.Controls.TextBox>().First();

        button.Click += async (_, _) =>
        {
            var text = textBox.Text;
            if (string.IsNullOrEmpty(text)) return;

            dialog.IsEnabled = false;
            button.Content = "Sending...";

            try
            {
                await _controller.SendTextUnicodeAsync(SelectedDevice!.Serial, text, _cts.Token).ConfigureAwait(false);
                Status = "Text sent (Unicode)";
                dialog.Close();
            }
            catch (Exception ex)
            {
                Status = $"Send failed: {ex.Message}";
            }
            finally
            {
                dialog.IsEnabled = true;
                button.Content = "Send";
            }
        };

        dialog.ShowDialog();
    }

    private async Task ShowDeviceInfoAsync()
    {
        if (SelectedDevice is null) return;

        try
        {
            Status = "Getting device info...";
            var info = await _controller.GetDeviceInfoAsync(SelectedDevice.Serial, _cts.Token).ConfigureAwait(false);
            
            var dialog = new System.Windows.Window
            {
                Title = "Device Info",
                Width = 450,
                Height = 500,
                WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
                Owner = System.Windows.Application.Current.MainWindow,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                Content = new System.Windows.Controls.ScrollViewer
                {
                    Content = new System.Windows.Controls.StackPanel
                    {
                        Margin = new System.Windows.Thickness(15),
                        Children =
                        {
                            CreateInfoRow("Model", info.Model),
                            CreateInfoRow("Brand", info.Brand),
                            CreateInfoRow("Manufacturer", info.Manufacturer),
                            CreateInfoRow("Android Version", info.AndroidVersion),
                            CreateInfoRow("SDK Version", info.SdkVersion),
                            CreateInfoRow("Screen Resolution", info.ScreenResolution),
                            CreateInfoRow("Battery", info.BatteryLevel),
                            CreateInfoRow("IP Address", info.IpAddress),
                            CreateInfoRow("Serial", info.Serial)
                        }
                    }
                }
            };
            dialog.ShowDialog();
            Status = "Device info retrieved";
        }
        catch (Exception ex)
        {
            Status = $"Device info failed: {ex.Message}";
        }
    }

    private static System.Windows.Controls.Grid CreateInfoRow(string label, string value)
    {
        var grid = new System.Windows.Controls.Grid
        {
            Margin = new System.Windows.Thickness(0, 5, 0, 5)
        };
        grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(120) });
        grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
        
        var labelBlock = new System.Windows.Controls.TextBlock { Text = label + ":", FontWeight = System.Windows.FontWeights.Bold, VerticalAlignment = System.Windows.VerticalAlignment.Center };
        var valueBlock = new System.Windows.Controls.TextBlock { Text = value, VerticalAlignment = System.Windows.VerticalAlignment.Center, TextWrapping = System.Windows.TextWrapping.Wrap };
        
        System.Windows.Controls.Grid.SetColumn(labelBlock, 0);
        System.Windows.Controls.Grid.SetColumn(valueBlock, 1);
        
        grid.Children.Add(labelBlock);
        grid.Children.Add(valueBlock);
        return grid;
    }

    public void Dispose()
    {
        _refreshTimer.Stop();
        _previewTimer.Stop();
        _cts.Cancel();
        _cts.Dispose();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    public async Task TapAsync(int x, int y)
    {
        if (SelectedDevice is null) return;
        await _controller.TapAsync(SelectedDevice.Serial, x, y, _cts.Token).ConfigureAwait(false);
    }

    public async Task SwipeAsync(int x1, int y1, int x2, int y2, int durationMs = 300)
    {
        if (SelectedDevice is null) return;
        await _controller.SwipeAsync(SelectedDevice.Serial, x1, y1, x2, y2, durationMs, _cts.Token).ConfigureAwait(false);
    }

    private void StopPreview()
    {
        _previewTimer.Stop();
        IsPreviewRunning = false;
        Status = "Preview stopped";
    }

    private async Task CapturePreviewAsync()
    {
        if (SelectedDevice is null) return;

        try
        {
            var screen = await _controller.CaptureScreenAsync(SelectedDevice.Serial, _cts.Token).ConfigureAwait(false);
            CurrentScreen = screen;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            StopPreview();
        }
    }

    private void CopyMcpConfig()
    {
        try
        {
            var exePath = System.Reflection.Assembly.GetEntryAssembly()?.Location;
            var exeDir = System.IO.Path.GetDirectoryName(exePath);
            var serverExe = System.IO.Path.Combine(exeDir!, "PhoneBridge.MCPServer.exe");
            var fallback = System.IO.Path.Combine(exeDir!, "PhoneBridge.MCPServer.dll");

            var config = $$"""
                {
                  "mcpServers": {
                    "phonebridge": {
                      "command": "{{(System.IO.File.Exists(serverExe) ? serverExe.Replace("\\", "\\\\") : "dotnet")}}",
                      "args": {{(System.IO.File.Exists(serverExe) ? "[]" : $"[\"run\", \"--project\", \"{fallback.Replace("\\", "\\\\")}\"]")}}
                    }
                  }
                }
                """;

            System.Windows.Clipboard.SetText(config);
            Status = "MCP config copied to clipboard";
        }
        catch (Exception ex)
        {
            Status = $"Copy failed: {ex.Message}";
        }
    }
}

public interface ICommand : System.Windows.Input.ICommand
{
    void NotifyCanExecuteChanged();
}

public sealed class AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;

    public async void Execute(object? parameter)
    {
        try
        {
            await execute().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Command error: {ex}");
        }
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        try { execute(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Command error: {ex}"); }
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}