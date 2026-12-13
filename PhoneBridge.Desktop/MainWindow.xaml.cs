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

        var keyCode = KeyToAdbKeyCode(e.Key);
        if (keyCode > 0)
        {
            _ = SendKeyEventAsync(keyCode);
            e.Handled = true;
        }
    }

    private async Task SendKeyEventAsync(int keyCode)
    {
        try
        {
            await ViewModel.Controller.SendKeyEventAsync(ViewModel.SelectedDevice!.Serial, keyCode.ToString(), CancellationToken.None).ConfigureAwait(false);
        }
        catch { }
    }

    private static int KeyToAdbKeyCode(Key key) => key switch
    {
        // Navigation
        Key.Back => 4,        // KEYCODE_BACK
        Key.Escape => 4,      // KEYCODE_BACK (Escape acts as back)
        Key.Home => 3,        // KEYCODE_HOME
        Key.Enter => 66,      // KEYCODE_ENTER
        Key.Tab => 61,        // KEYCODE_TAB
        Key.Space => 62,      // KEYCODE_SPACE
        Key.Delete => 67,     // KEYCODE_DEL

        // D-pad
        Key.Left => 21,       // KEYCODE_DPAD_LEFT
        Key.Right => 22,      // KEYCODE_DPAD_RIGHT
        Key.Up => 19,         // KEYCODE_DPAD_UP
        Key.Down => 20,       // KEYCODE_DPAD_DOWN
        Key.Prior => 92,      // KEYCODE_PAGE_UP
        Key.Next => 93,       // KEYCODE_PAGE_DOWN

        // Function keys
        Key.F1 => 131,        // KEYCODE_F1
        Key.F2 => 132,        // KEYCODE_F2
        Key.F3 => 133,        // KEYCODE_F3
        Key.F4 => 134,        // KEYCODE_F4
        Key.F5 => 135,        // KEYCODE_F5
        Key.F6 => 136,        // KEYCODE_F6
        Key.F7 => 137,        // KEYCODE_F7
        Key.F8 => 138,        // KEYCODE_F8
        Key.F9 => 139,        // KEYCODE_F9
        Key.F10 => 140,       // KEYCODE_F10
        Key.F11 => 141,       // KEYCODE_F11
        Key.F12 => 142,       // KEYCODE_F12

        // Volume/Media
        Key.VolumeUp => 24,   // KEYCODE_VOLUME_UP
        Key.VolumeDown => 25, // KEYCODE_VOLUME_DOWN
        Key.MediaPlayPause => 85,  // KEYCODE_MEDIA_PLAY_PAUSE
        Key.MediaNextTrack => 87,  // KEYCODE_MEDIA_NEXT
        Key.MediaPreviousTrack => 88, // KEYCODE_MEDIA_PREVIOUS

        // Letters (A-Z = 29-54)
        Key.A => 29, Key.B => 30, Key.C => 31, Key.D => 32, Key.E => 33,
        Key.F => 34, Key.G => 35, Key.H => 36, Key.I => 37, Key.J => 38,
        Key.K => 39, Key.L => 40, Key.M => 41, Key.N => 42, Key.O => 43,
        Key.P => 44, Key.Q => 45, Key.R => 46, Key.S => 47, Key.T => 48,
        Key.U => 49, Key.V => 50, Key.W => 51, Key.X => 52, Key.Y => 53, Key.Z => 54,

        // Digits (0-9 = 7-16)
        Key.D0 => 7, Key.D1 => 8, Key.D2 => 9, Key.D3 => 10, Key.D4 => 11,
        Key.D5 => 12, Key.D6 => 13, Key.D7 => 14, Key.D8 => 15, Key.D9 => 16,

        // Numpad
        Key.NumPad0 => 7, Key.NumPad1 => 8, Key.NumPad2 => 9, Key.NumPad3 => 10,
        Key.NumPad4 => 11, Key.NumPad5 => 12, Key.NumPad6 => 13, Key.NumPad7 => 14,
        Key.NumPad8 => 15, Key.NumPad9 => 16,

        // Symbols
        Key.OemMinus => 69,      // KEYCODE_MINUS
        Key.OemPlus => 70,       // KEYCODE_EQUALS
        Key.OemOpenBrackets => 71,  // KEYCODE_LEFT_BRACKET
        Key.OemCloseBrackets => 72, // KEYCODE_RIGHT_BRACKET
        Key.OemBackslash => 73,    // KEYCODE_BACKSLASH
        Key.OemSemicolon => 74,    // KEYCODE_SEMICOLON
        Key.OemQuotes => 75,       // KEYCODE_APOSTROPHE
        Key.OemComma => 55,        // KEYCODE_COMMA
        Key.OemPeriod => 56,       // KEYCODE_PERIOD
        Key.OemQuestion => 76,     // KEYCODE_SLASH
        Key.OemTilde => 68,        // KEYCODE_GRAVE

        _ => 0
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