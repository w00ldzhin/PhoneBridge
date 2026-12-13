using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using PhoneBridge.Core;

namespace PhoneBridge.Desktop;

public partial class MainWindow : Window
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;
    private Point? _dragStart;
    private AndroidDevice? _dragDevice;

    public MainWindow()
    {
        InitializeComponent();

        var controller = new AdbDeviceController(new AdbProcessRunner());
        var vm = new MainViewModel(controller);
        DataContext = vm;

        Loaded += async (_, _) => await vm.InitializeAsync().ConfigureAwait(false);
        PreviewKeyDown += Window_PreviewKeyDown;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        ViewModel.Dispose();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (ViewModel.SelectedDevice is null || ViewModel.CurrentScreen is null) return;

        // Don't intercept if focused on text input
        if (e.OriginalSource is System.Windows.Controls.TextBox) return;

        var keyEvent = KeyToAdbKeyEvent(e.Key);
        if (keyEvent is not null)
        {
            _ = SendKeyEventAsync(keyEvent);
            e.Handled = true;
        }
    }

    private async Task SendKeyEventAsync(string keyEvent)
    {
        try
        {
            await ViewModel.Controller.SendKeyEventAsync(ViewModel.SelectedDevice!.Serial, keyEvent, CancellationToken.None).ConfigureAwait(false);
        }
        catch { }
    }

    private static string? KeyToAdbKeyEvent(Key key) => key switch
    {
        Key.Back => "KEYCODE_BACK",
        Key.Home => "KEYCODE_HOME",
        Key.Enter => "KEYCODE_ENTER",
        Key.Escape => "KEYCODE_ESCAPE",
        Key.Tab => "KEYCODE_TAB",
        Key.Space => "KEYCODE_SPACE",
        Key.Delete => "KEYCODE_DEL",
        Key.Left => "KEYCODE_DPAD_LEFT",
        Key.Right => "KEYCODE_DPAD_RIGHT",
        Key.Up => "KEYCODE_DPAD_UP",
        Key.Down => "KEYCODE_DPAD_DOWN",
        Key.F1 => "KEYCODE_F1",
        Key.F2 => "KEYCODE_F2",
        Key.F3 => "KEYCODE_F3",
        Key.F4 => "KEYCODE_F4",
        Key.F5 => "KEYCODE_F5",
        Key.F6 => "KEYCODE_F6",
        Key.F7 => "KEYCODE_F7",
        Key.F8 => "KEYCODE_F8",
        Key.F9 => "KEYCODE_F9",
        Key.F10 => "KEYCODE_F10",
        Key.F11 => "KEYCODE_F11",
        Key.F12 => "KEYCODE_F12",
        Key.VolumeUp => "KEYCODE_VOLUME_UP",
        Key.VolumeDown => "KEYCODE_VOLUME_DOWN",
        Key.MediaPlayPause => "KEYCODE_MEDIA_PLAY_PAUSE",
        Key.MediaNextTrack => "KEYCODE_MEDIA_NEXT",
        Key.MediaPreviousTrack => "KEYCODE_MEDIA_PREVIOUS",
        _ => null
    };

    private void PreviewImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.SelectedDevice is null || ViewModel.CurrentScreen is null) return;

        var image = (System.Windows.Controls.Image)sender;
        var pos = e.GetPosition(image);
        _dragStart = pos;
        _dragDevice = ViewModel.SelectedDevice;
        image.CaptureMouse();
    }

    private void PreviewImage_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is null || _dragDevice is null || ViewModel.CurrentScreen is null) return;

        var image = (System.Windows.Controls.Image)sender;
        var pos = e.GetPosition(image);

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            var dx = Math.Abs(pos.X - _dragStart.Value.X);
            var dy = Math.Abs(pos.Y - _dragStart.Value.Y);

            if (dx > 5 || dy > 5)
            {
                var start = MapToDevice(_dragStart.Value, image);
                var end = MapToDevice(pos, image);
                _ = ViewModel.SwipeAsync((int)start.X, (int)start.Y, (int)end.X, (int)end.Y, 300);
                _dragStart = pos;
            }
        }
    }

    private void PreviewImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var image = (System.Windows.Controls.Image)sender;
        image.ReleaseMouseCapture();

        if (_dragStart is not null && _dragDevice is not null && ViewModel.CurrentScreen is not null)
        {
            var pos = e.GetPosition(image);
            var dx = Math.Abs(pos.X - _dragStart.Value.X);
            var dy = Math.Abs(pos.Y - _dragStart.Value.Y);

            if (dx <= 5 && dy <= 5)
            {
                var devicePoint = MapToDevice(pos, image);
                _ = ViewModel.TapAsync((int)devicePoint.X, (int)devicePoint.Y);
            }
        }

        _dragStart = null;
        _dragDevice = null;
    }

    private void TextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel.SelectedDevice is not null)
        {
            if (!string.IsNullOrWhiteSpace(ViewModel.TextInput))
            {
                _ = ViewModel.SendTextAsync();
            }
            e.Handled = true;
        }
    }

    private Point MapToDevice(Point imagePoint, System.Windows.Controls.Image image)
    {
        var source = image.Source as BitmapSource;
        if (source is null || ViewModel.CurrentScreen is null) return new Point(0, 0);

        var imgWidth = source.PixelWidth;
        var imgHeight = source.PixelHeight;

        var ctrlWidth = image.ActualWidth;
        var ctrlHeight = image.ActualHeight;

        if (ctrlWidth <= 0 || ctrlHeight <= 0) return new Point(0, 0);

        var scaleX = imgWidth / ctrlWidth;
        var scaleY = imgHeight / ctrlHeight;
        var scale = Math.Min(scaleX, scaleY);

        var displayedWidth = imgWidth / scale;
        var displayedHeight = imgHeight / scale;

        var offsetX = (ctrlWidth - displayedWidth) / 2;
        var offsetY = (ctrlHeight - displayedHeight) / 2;

        var x = (imagePoint.X - offsetX) * scale;
        var y = (imagePoint.Y - offsetY) * scale;

        x = Math.Clamp(x, 0, imgWidth - 1);
        y = Math.Clamp(y, 0, imgHeight - 1);

        return new Point((int)x, (int)y);
    }
}