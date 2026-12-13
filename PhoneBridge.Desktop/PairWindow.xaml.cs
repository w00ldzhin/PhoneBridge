using System.Windows;
using PhoneBridge.Core;

namespace PhoneBridge.Desktop;

public partial class PairWindow : Window
{
    private readonly IDeviceController _controller;
    private readonly CancellationToken _cancellationToken;

    public PairWindow(IDeviceController controller, CancellationToken cancellationToken)
    {
        InitializeComponent();
        _controller = controller;
        _cancellationToken = cancellationToken;
    }

    private async void PairButton_Click(object sender, RoutedEventArgs e)
    {
        var ipPort = IpPortBox.Text.Trim();
        var code = CodeBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(ipPort) || string.IsNullOrWhiteSpace(code))
        {
            MessageBox.Show("Please enter both IP:port and pairing code");
            return;
        }

        if (!ipPort.Contains(':'))
        {
            MessageBox.Show("IP:port format required (e.g. 192.168.1.100:38201)");
            return;
        }

        var parts = ipPort.Split(':');
        if (!int.TryParse(parts[1], out var port))
        {
            MessageBox.Show("Invalid port number");
            return;
        }

        var ip = parts[0];

        if (code.Length != 6 || !code.All(char.IsDigit))
        {
            MessageBox.Show("Pairing code must be 6 digits");
            return;
        }

        IsEnabled = false;
        PairButton.Content = "Pairing...";

        try
        {
            var success = await _controller.PairWirelessAsync(
                ip, port, CodeBox.Text.Trim(), _cancellationToken);

            if (success)
            {
                MessageBox.Show("Paired and connected successfully!", "Success");
                DialogResult = true;
                Close();
            }
            else
            {
                MessageBox.Show("Pairing failed. Check code and try again.");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Pairing error: {ex.Message}");
        }
        finally
        {
            IsEnabled = true;
            PairButton.Content = "Pair & Connect";
        }
    }
}