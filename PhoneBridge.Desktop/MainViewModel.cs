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
        AutoConnectWifiCommand = new AsyncRelayCommand(AutoConnectWifiAsync);
        ScanWifiCommand = new AsyncRelayCommand(ScanWifiAsync);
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
    public ICommand ConnectWifiCommand { get; }
    public ICommand AutoConnectWifiCommand { get; }
    public ICommand ScanWifiCommand { get; }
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

    private async Task AutoConnectWifiAsync()
    {
        Status = "Scanning for Wi-Fi devices...";
        
        // Common hotspot IPs
        var commonIps = new[]
        {
            "192.168.43.1",    // Android default hotspot
            "192.168.1.1",
            "192.168.0.1",
            "10.0.0.1",
            "172.20.10.1"      // iOS hotspot
        };

        var runner = new AdbProcessRunner();
        
        foreach (var ip in commonIps)
        {
            try
            {
                Status = $"Trying {ip}:5555...";
                var result = await runner.RunAsync(["connect", $"{ip}:5555"], _cts.Token).ConfigureAwait(false);
                if (result.IsSuccess && result.StdOut.Contains("connected", StringComparison.OrdinalIgnoreCase))
                {
                    await LoadDevicesAsync().ConfigureAwait(false);
                    var device = Devices.FirstOrDefault(d => d.Serial.StartsWith(ip));
                    if (device is not null)
                    {
                        SelectedDevice = device;
                        await ConnectAsync().ConfigureAwait(false);
                        Status = $"Auto-connected to {ip}";
                        return;
                    }
                }
            }
            catch { }
        }

        // Scan local subnet for port 5555
        var localIp = GetLocalIpAddress();
        if (!string.IsNullOrEmpty(localIp))
        {
            var parts = localIp.Split('.');
            if (parts.Length == 4)
            {
                var baseIp = $"{parts[0]}.{parts[1]}.{parts[2]}";
                Status = $"Scanning subnet {baseIp}.x...";
                
                var tasks = new List<Task>();
                for (int i = 1; i < 255; i++)
                {
                    var testIp = $"{baseIp}.{i}";
                    if (testIp == localIp) continue;
                    
                    tasks.Add(Task.Run(async () =>
                    {
                        try
                        {
                            var r = await runner.RunAsync(["connect", $"{testIp}:5555"], CancellationToken.None).ConfigureAwait(false);
                            if (r.IsSuccess && r.StdOut.Contains("connected", StringComparison.OrdinalIgnoreCase))
                            {
                                await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
                                {
                                    await LoadDevicesAsync().ConfigureAwait(false);
                                    var d = Devices.FirstOrDefault(dev => dev.Serial.StartsWith(testIp));
                                    if (d is not null)
                                    {
                                        SelectedDevice = d;
                                        await ConnectAsync().ConfigureAwait(false);
                                        Status = $"Auto-connected to {testIp}";
                                    }
                                });
                            }
                        }
                        catch { }
                    }));
                }
                
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
        }

        Status = "Wi-Fi scan complete";
    }

    private static string? GetLocalIpAddress()
    {
        try
        {
            var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
            foreach (var ip in host.AddressList)
            {
                if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    return ip.ToString();
                }
            }
        }
        catch { }
        return null;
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

    private async Task ScanWifiAsync()
    {
        try
        {
            Status = "Scanning Wi-Fi network for devices...";
            var devices = await _controller.ScanWifiDevicesAsync(_cts.Token).ConfigureAwait(false);
            
            if (devices.Count == 0)
            {
                Status = "No Wi-Fi devices found on port 5555";
                return;
            }

            // Show simple dialog with list of devices
            var deviceList = string.Join("\n", devices.Select(d => $"{d.DisplayName} - {(d.IsAuthorized ? "Authorized" : "Unauthorized")}"));
            
            var dialog = new System.Windows.Window
            {
                Title = "Wi-Fi Devices Found",
                Width = 500,
                Height = 400,
                WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
                Owner = System.Windows.Application.Current.MainWindow,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                Content = new System.Windows.Controls.TextBox
                {
                    Text = deviceList,
                    IsReadOnly = true,
                    VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                    Margin = new System.Windows.Thickness(10),
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontSize = 12
                }
            };

            dialog.ShowDialog();
            
            // If user wants to connect, they can use Connect Wi-Fi button with the IP
            Status = $"Found {devices.Count} Wi-Fi device(s). Use 'Connect Wi-Fi' to connect.";
        }
        catch (Exception ex)
        {
            Status = $"Wi-Fi scan failed: {ex.Message}";
        }
    }

    private async Task PairWirelessAsync()
    {
        var dialog = new System.Windows.Window
        {
            Title = "Wireless Debugging Pairing",
            Width = 450,
            Height = 280,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Owner = System.Windows.Application.Current.MainWindow,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            Content = new System.Windows.Controls.StackPanel
            {
                Margin = new System.Windows.Thickness(20),
                Children =
                {
                    new System.Windows.Controls.TextBlock 
                    { 
                        Text = "On your phone: Settings > Developer options > Wireless debugging > Pair with pairing code\n\nEnter the IP:port and 6-digit code shown on your phone:",
                        TextWrapping = System.Windows.TextWrapping.Wrap,
                        Margin = new System.Windows.Thickness(0,0,0,15)
                    },
                    new System.Windows.Controls.StackPanel
                    {
                        Orientation = System.Windows.Controls.Orientation.Horizontal,
                        Margin = new System.Windows.Thickness(0,0,0,10),
                        Children =
                        {
                            new System.Windows.Controls.TextBlock { Text = "IP:port:", Width = 80, VerticalAlignment = System.Windows.VerticalAlignment.Center },
                            new System.Windows.Controls.TextBox { Name = "IpPortBox", Width = 200, VerticalAlignment = System.Windows.VerticalAlignment.Center, ToolTip = "Example: 192.168.1.100:38201" }
                        }
                    },
                    new System.Windows.Controls.StackPanel
                    {
                        Orientation = System.Windows.Controls.Orientation.Horizontal,
                        Margin = new System.Windows.Thickness(0,0,0,15),
                        Children =
                        {
                            new System.Windows.Controls.TextBlock { Text = "Pairing code:", Width = 80, VerticalAlignment = System.Windows.VerticalAlignment.Center },
                            new System.Windows.Controls.TextBox { Name = "CodeBox", Width = 200, VerticalAlignment = System.Windows.VerticalAlignment.Center, MaxLength = 6, ToolTip = "6-digit code from phone" }
                        }
                    },
                    new System.Windows.Controls.Button
                    {
                        Name = "PairButton",
                        Content = "Pair & Connect",
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                        Padding = new System.Windows.Thickness(20, 8, 20, 8)
                    }
                }
            }
        };

        var ipPortBox = ((System.Windows.Controls.StackPanel)dialog.Content).Children.OfType<System.Windows.Controls.TextBox>().First(t => t.Name == "IpPortBox");
        var codeBox = ((System.Windows.Controls.StackPanel)dialog.Content).Children.OfType<System.Windows.Controls.TextBox>().First(t => t.Name == "CodeBox");
        var pairButton = ((System.Windows.Controls.StackPanel)dialog.Content).Children.OfType<System.Windows.Controls.Button>().First();

        pairButton.Click += async (_, _) =>
        {
            var ipPort = ipPortBox.Text.Trim();
            var code = codeBox.Text.Trim();

            if (string.IsNullOrWhiteSpace(ipPort) || string.IsNullOrWhiteSpace(code))
            {
                Status = "Please enter both IP:port and pairing code";
                return;
            }

            if (!ipPort.Contains(':'))
            {
                Status = "IP:port format required (e.g. 192.168.1.100:38201)";
                return;
            }

            var parts = ipPort.Split(':');
            if (!int.TryParse(parts[1], out var port))
            {
                Status = "Invalid port number";
                return;
            }

            var ip = parts[0];

            if (code.Length != 6 || !code.All(char.IsDigit))
            {
                Status = "Pairing code must be 6 digits";
                return;
            }

            dialog.IsEnabled = false;
            pairButton.Content = "Pairing...";

            try
            {
                Status = $"Pairing with {ip}:{port}...";
                var success = await _controller.PairWirelessAsync(ip, port, code, _cts.Token).ConfigureAwait(false);
                
                if (success)
                {
                    Status = "Paired and connected successfully!";
                    await LoadDevicesAsync().ConfigureAwait(false);
                    
                    // Auto-select the newly connected device
                    var device = Devices.FirstOrDefault(d => d.Serial.StartsWith(ip));
                    if (device is not null)
                    {
                        SelectedDevice = device;
                        await ConnectAsync().ConfigureAwait(false);
                    }
                    
                    dialog.Close();
                }
                else
                {
                    Status = "Pairing failed. Check code and try again.";
                }
            }
            catch (Exception ex)
            {
                Status = $"Pairing error: {ex.Message}";
            }
            finally
            {
                dialog.IsEnabled = true;
                pairButton.Content = "Pair & Connect";
            }
        };

        dialog.ShowDialog();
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
