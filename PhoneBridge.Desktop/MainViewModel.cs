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
    private readonly CancellationTokenSource _cts = new();
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _previewTimer;

    public IDeviceController Controller => _controller;

    private ObservableCollection<AndroidDevice> _devices = [];
    private AndroidDevice? _selectedDevice;
    private byte[]? _currentScreen;
    private string _status = "Ready";
    private bool _isPreviewRunning;

    public MainViewModel() : this(new AdbDeviceController(new AdbProcessRunner()))
    {
    }

    public MainViewModel(IDeviceController controller)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _refreshTimer.Tick += async (_, _) => await LoadDevicesAsync().ConfigureAwait(false);

        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _previewTimer.Tick += async (_, _) => await CapturePreviewAsync().ConfigureAwait(false);

        RefreshCommand = new AsyncRelayCommand(LoadDevicesAsync);
        ConnectCommand = new AsyncRelayCommand(ConnectAsync, () => SelectedDevice is not null);
        DisconnectCommand = new AsyncRelayCommand(DisconnectAsync, () => SelectedDevice is not null);
        ConnectWifiCommand = new AsyncRelayCommand(ConnectWifiAsync);
        SendTextCommand = new AsyncRelayCommand(SendTextAsync, () => SelectedDevice is not null && !string.IsNullOrWhiteSpace(TextInput));
        CopyMcpConfigCommand = new RelayCommand(CopyMcpConfig);

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SelectedDevice) or nameof(TextInput))
            {
                ConnectCommand.NotifyCanExecuteChanged();
                DisconnectCommand.NotifyCanExecuteChanged();
                SendTextCommand.NotifyCanExecuteChanged();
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
                SendTextCommand.NotifyCanExecuteChanged();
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

    public string TextInput { get; set; } = string.Empty;

    public ICommand RefreshCommand { get; }
    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand ConnectWifiCommand { get; }
    public ICommand SendTextCommand { get; }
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

    private async Task ConnectWifiAsync()
    {
        var dialog = new System.Windows.Window
        {
            Title = "Connect via Wi-Fi",
            Width = 350,
            Height = 180,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Owner = System.Windows.Application.Current.MainWindow,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            Content = new System.Windows.Controls.StackPanel
            {
                Margin = new System.Windows.Thickness(15),
                Children =
                {
                    new System.Windows.Controls.TextBlock { Text = "Enter device IP:port (e.g. 192.168.1.100:5555)", Margin = new System.Windows.Thickness(0,0,0,5) },
                    new System.Windows.Controls.TextBox { Name = "IpBox", Margin = new System.Windows.Thickness(0,0,0,10) },
                    new System.Windows.Controls.Button
                    {
                        Content = "Connect",
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                        Padding = new System.Windows.Thickness(20, 5, 20, 5)
                    }
                }
            }
        };

        var button = ((System.Windows.Controls.StackPanel)dialog.Content).Children.OfType<System.Windows.Controls.Button>().First();
        var ipBox = ((System.Windows.Controls.StackPanel)dialog.Content).Children.OfType<System.Windows.Controls.TextBox>().First();

        bool connected = false;
        button.Click += async (_, _) =>
        {
            var input = ipBox.Text.Trim();
            if (string.IsNullOrEmpty(input)) return;

            dialog.IsEnabled = false;
            button.Content = "Connecting...";

            try
            {
                var runner = new AdbProcessRunner();
                var result = await runner.RunAsync(["connect", input], _cts.Token).ConfigureAwait(false);
                if (result.IsSuccess && result.StdOut.Contains("connected", StringComparison.OrdinalIgnoreCase))
                {
                    connected = true;
                    await LoadDevicesAsync().ConfigureAwait(false);
                    dialog.Close();
                }
                else
                {
                    Status = $"Wi-Fi connect failed: {result.StdOut}";
                }
            }
            catch (Exception ex)
            {
                Status = $"Wi-Fi connect error: {ex.Message}";
            }
            finally
            {
                dialog.IsEnabled = true;
                button.Content = "Connect";
            }
        };

        dialog.ShowDialog();

        if (connected && SelectedDevice is not null)
        {
            await ConnectAsync().ConfigureAwait(false);
        }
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

    public async Task SendTextAsync()
    {
        if (SelectedDevice is null || string.IsNullOrWhiteSpace(TextInput)) return;

        try
        {
            await _controller.InputTextAsync(SelectedDevice.Serial, TextInput, _cts.Token).ConfigureAwait(false);
            Status = "Text sent";
            TextInput = string.Empty;
            OnPropertyChanged(nameof(TextInput));
        }
        catch (Exception ex)
        {
            Status = $"Send failed: {ex.Message}";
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
