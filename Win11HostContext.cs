using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace TaskbarMeterBand
{
    internal sealed class Win11HostContext : IDisposable
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "TaskbarMeter.Win11";

        private readonly Application _app;
        private readonly AppSettings _settings = AppSettings.Current;
        private readonly Forms.NotifyIcon _tray;
        private readonly Forms.ContextMenuStrip _menu;
        private readonly Forms.ToolStripMenuItem _miShow;
        private readonly Forms.ToolStripMenuItem _miAuto;
        private MeterControl _meter;
        private MainWindow _window;
        private SettingsForm _settingsForm;
        private bool _disposed;
        private bool _recreating;

        public Win11HostContext(Application app)
        {
            _app = app;
            _miShow = new Forms.ToolStripMenuItem("Bandı göster");
            _miShow.Click += (_, __) => SetHidden(!_settings.BandHidden);
            var miSettings = new Forms.ToolStripMenuItem("Ayarlar...");
            miSettings.Click += (_, __) => OpenSettings();
            _miAuto = new Forms.ToolStripMenuItem("Windows ile başlat");
            _miAuto.Click += (_, __) => SetAutostart(!IsAutostart());
            var miExit = new Forms.ToolStripMenuItem("Çıkış");
            miExit.Click += (_, __) => ExitApp();

            _menu = new Forms.ContextMenuStrip();
            _menu.Items.AddRange(new Forms.ToolStripItem[]
            {
                _miShow, miSettings, new Forms.ToolStripSeparator(), _miAuto,
                new Forms.ToolStripSeparator(), miExit
            });
            _menu.Opening += (_, __) =>
            {
                _miShow.Checked = !_settings.BandHidden;
                _miAuto.Checked = IsAutostart();
            };

            _tray = new Forms.NotifyIcon
            {
                Icon = LoadTrayIcon(_settings.BandHidden),
                Text = "Taskbar Meter",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _tray.DoubleClick += (_, __) => SetHidden(!_settings.BandHidden);
        }

        public async Task StartAsync()
        {
            if (!_settings.BandHidden)
                await ShowBandAsync();
        }

        private async Task ShowBandAsync()
        {
            if (_window != null || _disposed) return;
            try
            {
                _meter = new MeterControl(_settings);
                _meter.SettingsRequested += OpenSettings;
                _window = new MainWindow(_meter, _settings);
                _window.RecreateRequested += (_, __) => RecreateBand();
                await _window.PrepareTaskbarContentAsync();
                if (_window != null && !_disposed)
                    _window.Show();
                Log.Write("Windows 11 taskbar içeriği bağlandı");
            }
            catch (Exception ex)
            {
                Log.Write("Windows 11 taskbar bağlantısı başarısız: " + ex);
                CloseBand();
            }
        }

        private async void RecreateBand()
        {
            if (_recreating || _disposed || _settings.BandHidden) return;
            _recreating = true;
            try
            {
                CloseBand();
                await Task.Delay(250);
                await ShowBandAsync();
            }
            finally { _recreating = false; }
        }

        private void CloseBand()
        {
            var oldWindow = _window;
            _window = null;
            if (oldWindow != null)
            {
                try { oldWindow.Close(); } catch { }
            }
            if (_meter != null)
            {
                try { _meter.Dispose(); } catch { }
                _meter = null;
            }
        }

        private void SetHidden(bool hidden)
        {
            _settings.BandHidden = hidden;
            _settings.Save();
            try { _tray.Icon = LoadTrayIcon(hidden); } catch { }
            if (hidden) CloseBand();
            else _ = ShowBandAsync();
        }

        private void OpenSettings()
        {
            try
            {
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                {
                    _settingsForm.Activate();
                    return;
                }
                _settingsForm = new SettingsForm(_settings, () => _window?.RefreshSettings());
                _settingsForm.Show();
            }
            catch (Exception ex) { Log.Write("Ayarlar açılamadı: " + ex); }
        }

        private static bool IsAutostart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && key.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        private static void SetAutostart(bool enabled)
        {
            try
            {
                string exe = Environment.ProcessPath;
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enabled) key.SetValue(RunName, "\"" + exe + "\"");
                    else key.DeleteValue(RunName, false);
                }
                using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true))
                {
                    if (approved != null && approved.GetValue(RunName) != null)
                        approved.DeleteValue(RunName, false);
                }
                Log.Write("Windows ile başlat " + (enabled ? "açıldı" : "kapatıldı"));
            }
            catch (Exception ex) { Log.Write("Otomatik başlatma ayarı değişmedi: " + ex.Message); }
        }

        private void ExitApp()
        {
            _settings.Save();
            Dispose();
            _app.Shutdown();
        }

        private static Icon LoadTrayIcon(bool hidden)
        {
            try
            {
                string name = hidden ? "icon2.ico" : "icon1.ico";
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
                if (File.Exists(path)) return new Icon(path, Forms.SystemInformation.SmallIconSize);
            }
            catch (Exception ex) { Log.Write("Simge okunamadı: " + ex.Message); }
            return (Icon)SystemIcons.Application.Clone();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CloseBand();
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            try { _menu.Dispose(); } catch { }
            try { if (_settingsForm != null && !_settingsForm.IsDisposed) _settingsForm.Close(); } catch { }
        }
    }
}
