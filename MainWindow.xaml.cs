
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Deskband11Lib.Core;
using Deskband11Lib.Wpf;

namespace TaskbarMeterBand
{
    public partial class MainWindow : Window
    {
        private readonly MeterControl _meter;
        private readonly AppSettings _settings;
        private readonly DispatcherTimer _renderTimer;
        private readonly MeterBitmapRenderer _renderer;
        private readonly TaskbarContentHostOptions _hostOptions;

        public TaskbarContentHost TaskbarHost { get; }
        public event EventHandler RecreateRequested;

        public MainWindow(MeterControl meter, AppSettings settings)
        {
            InitializeComponent();

            _meter = meter;
            _settings = settings;
            _renderer = new MeterBitmapRenderer();

            Width = Math.Max(40, _settings.ContentWidth());
            Height = 48;

            _hostOptions = new TaskbarContentHostOptions
            {
                PreferredWidth = Width,
                PreferredHeight = Height,
                Placement = TaskbarContentPlacement.BeforeNotificationArea,
                TrackTaskbarButtons = true,
                TrackNotificationArea = true,
                LayoutRefreshInterval = TimeSpan.FromMilliseconds(500),
                HighRefreshRateMode = false
            };

            TaskbarHost = new TaskbarContentHost(this, Root, _hostOptions);

            TaskbarHost.TaskbarWindowRecreated +=
                (_, __) => RequestRecreate("Explorer görev çubuğu yeniden oluşturuldu");

            TaskbarHost.TaskbarDpiChanged +=
                (_, __) => RequestRecreate("Görev çubuğu DPI değişti");

            TaskbarHost.TaskbarWindowDisappeared +=
                (_, __) => RequestRecreate("Hedef görev çubuğu kayboldu");

            _renderTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(33)
            };

            _renderTimer.Tick += (_, __) => RenderMeter();

            Loaded += (_, __) =>
            {
                RenderMeter();
                _renderTimer.Start();
            };

            Closed += (_, __) =>
            {
                _renderTimer.Stop();
                _renderer.Dispose();
                TaskbarHost.Dispose();
            };
        }

        public Task PrepareTaskbarContentAsync()
        {
            return TaskbarHost.AttachWhenLayoutReadyAsync();
        }

        public void RefreshSettings()
        {
            double newWidth = Math.Max(40, _settings.ContentWidth());

            if (Math.Abs(newWidth - Width) > 0.5)
            {
                RequestRecreate("Gösterge genişliği değişti");
                return;
            }

            RenderMeter();
        }

        private void RequestRecreate(string reason)
        {
            Log.Write("Taskbar host yeniden kurulacak: " + reason);

            Dispatcher.BeginInvoke(
                new Action(() => RecreateRequested?.Invoke(this, EventArgs.Empty)));
        }

        private void RenderMeter()
        {
            if (!IsLoaded ||
                MeterImage.ActualWidth <= 0 ||
                MeterImage.ActualHeight <= 0)
            {
                return;
            }

            try
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(MeterImage);

                int width = Math.Max(
                    1,
                    (int)Math.Ceiling(MeterImage.ActualWidth * dpi.DpiScaleX));

                int height = Math.Max(
                    1,
                    (int)Math.Ceiling(MeterImage.ActualHeight * dpi.DpiScaleY));

                Log.Write(
                    $"MeterImage: {MeterImage.ActualWidth}x{MeterImage.ActualHeight}");

                ImageSource frame = _renderer.Render(
                    _meter,
                    width,
                    height,
                    (float)dpi.DpiScaleX,
                    _settings.TransparentBackground);

                Log.Write($"Renderer: {frame.Width}x{frame.Height}");

                if (!ReferenceEquals(MeterImage.Source, frame))
                    MeterImage.Source = frame;
            }
            catch (Exception ex)
            {
                Log.Write("WPF render hatası: " + ex);
            }
        }

        private void MeterImage_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || e.ClickCount != 2)
                return;

            DpiScale dpi = VisualTreeHelper.GetDpi(MeterImage);

            int x = (int)Math.Round(
                e.GetPosition(MeterImage).X * dpi.DpiScaleX);

            _meter.HandlePointerDoubleClick(x);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Mevcut GDI+ çizimini, WPF'nin transparan/layered host penceresine
    /// HwndHost kullanmadan aktarır.
    /// </summary>
    internal sealed class MeterBitmapRenderer : IDisposable
    {
        private Bitmap _bitmap;
        private WriteableBitmap _writeable;
        private byte[] _pixels;
        private int _width;
        private int _height;
        private float _scale;

        public ImageSource Render(
            MeterControl meter,
            int width,
            int height,
            float scale,
            bool transparent)
        {
            EnsureBuffers(width, height, scale);

            using (Graphics g = Graphics.FromImage(_bitmap))
            {
                meter.RenderFrame(g, width, height, scale, transparent);
            }

            BitmapData data = _bitmap.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb);

            try
            {
                int rowBytes = width * 4;

                for (int y = 0; y < height; y++)
                {
                    IntPtr source = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(
                            data.Scan0,
                            (height - 1 - y) * -data.Stride);

                    Marshal.Copy(
                        source,
                        _pixels,
                        y * rowBytes,
                        rowBytes);
                }

                _writeable.WritePixels(
                    new Int32Rect(0, 0, width, height),
                    _pixels,
                    rowBytes,
                    0);
            }
            finally
            {
                _bitmap.UnlockBits(data);
            }

            return _writeable;
        }

        private void EnsureBuffers(int width, int height, float scale)
        {
            bool sizeChanged =
                _bitmap == null ||
                width != _width ||
                height != _height;

            bool scaleChanged =
                Math.Abs(scale - _scale) > 0.001f;

            if (!sizeChanged && !scaleChanged)
                return;

            if (sizeChanged)
            {
                _bitmap?.Dispose();

                _width = width;
                _height = height;

                _bitmap = new Bitmap(
                    width,
                    height,
                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb);

                _pixels = new byte[width * height * 4];
            }

            _scale = scale;

            _writeable = new WriteableBitmap(
                width,
                height,
                96.0 * scale,
                96.0 * scale,
                PixelFormats.Pbgra32,
                null);
        }

        public void Dispose()
        {
            _bitmap?.Dispose();
            _bitmap = null;
            _writeable = null;
            _pixels = null;
        }
    }
}
