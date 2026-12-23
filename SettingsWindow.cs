using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Ayarlar penceresi: üstte büyük canlı önizleme, altında sekmeler (Genel / Ses / İndirme / Yükleme),
    /// en altta ön ayar, dışa/içe aktarma ve varsayılana dönme düğmeleri.
    /// Değişiklikler anında araç çubuğuna yansır ve kısa gecikmeyle dosyaya kaydedilir.
    /// </summary>
    public class SettingsForm : Form
    {
        readonly AppSettings _s;
        readonly Action _changed;
        readonly Func<float, Bitmap> _preview;
        readonly PictureBox _pic;
        readonly Label _picNote;
        readonly System.Windows.Forms.Timer _previewTimer;
        readonly PropertyGrid[] _slotGrids;
        readonly ContextMenuStrip _presetMenu = new ContextMenuStrip();
        TabControl _tabs;
        PropertyGrid _generalGrid;
        Button _bPreset, _bExport, _bImport, _bReset;
        ComboBox _language;
        Label _languageLabel;

        public SettingsForm(AppSettings s, Action changed, Func<float, Bitmap> preview)
        {
            _s = s;
            _changed = changed;
            _preview = preview;

            Text = UiText.T("Taskbar Meter – Ayarlar", _s);
            TopMost = true;
            RestoreBounds_();

            // ---- önizleme ----
            var previewBox = new Panel { Dock = DockStyle.Top, Height = 130, BackColor = Color.FromArgb(32, 32, 32) };
            _pic = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.FromArgb(32, 32, 32) };
            _picNote = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.Gainsboro,
                Text = UiText.T("Önizleme için bant görünür olmalı", _s), Visible = false
            };
            previewBox.Controls.Add(_picNote);
            previewBox.Controls.Add(_pic);

            // ---- sekmeler ----
            _tabs = new TabControl { Dock = DockStyle.Fill };
            _tabs.TabPages.Add(Page("Genel", s, out _generalGrid));
            _slotGrids = new PropertyGrid[s.Slots.Length];
            for (int i = 0; i < s.Slots.Length; i++)
            {
                PropertyGrid g;
                _tabs.TabPages.Add(Page(SlotTitle(s.Slots[i]), s.Slots[i], out g));
                _slotGrids[i] = g;
            }

            // ---- alt düğmeler ----
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(6, 6, 6, 4), WrapContents = false };
            _bPreset = new Button { AutoSize = true };
            _bExport = new Button { AutoSize = true };
            _bImport = new Button { AutoSize = true };
            _bReset = new Button { AutoSize = true };
            _bPreset.Click += (_, __) => { BuildPresetMenu(); _presetMenu.Show(_bPreset, new Point(0, _bPreset.Height)); };
            _bExport.Click += (_, __) => Export();
            _bImport.Click += (_, __) => Import();
            _bReset.Click += (_, __) => ResetDefaults();
            bottom.Controls.AddRange(new Control[] { _bPreset, _bExport, _bImport, _bReset });

            var languageBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(8, 6, 8, 2), WrapContents = false };
            _languageLabel = new Label { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 4, 4, 0) };
            _language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
            _language.Items.AddRange(new object[] { "Türkçe", "English" });
            _language.SelectedIndex = _s.UiLanguage == "en" ? 1 : 0;
            _language.SelectedIndexChanged += (_, __) => { string next = _language.SelectedIndex == 1 ? "en" : "tr"; if (_s.UiLanguage == next) return; _s.UiLanguage = next; _s.Save(); ApplyLanguage(); };
            languageBar.Controls.AddRange(new Control[] { _languageLabel, _language });
            Controls.Add(_tabs);
            Controls.Add(bottom);
            Controls.Add(previewBox);
            Controls.Add(languageBar);
            ApplyLanguage();

            // PropertyGrid değişikliklerini ortak yere bağla
            foreach (var g in new[] { _generalGrid }.Concat(_slotGrids))
                g.PropertyValueChanged += (_, __) => { g.Refresh(); Changed(); };

            ResizeEnd += (_, __) => { RememberBounds(); _s.SaveSoon(); };

            _previewTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _previewTimer.Tick += (_, __) => UpdatePreview();
            _previewTimer.Start();

            FormClosing += (_, __) => RememberBounds();
            FormClosed += (_, __) =>
            {
                _previewTimer.Stop();
                _previewTimer.Dispose();
                var old = _pic.Image; _pic.Image = null; if (old != null) old.Dispose();
                s.Save();
            };
        }

        /// <summary>Kaydedilmiş pencere boyutu/konumu varsa onu, yoksa ekrana sığan büyük bir varsayılanı uygular.</summary>
        void RestoreBounds_()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            if (_s.SettingsW > 200 && _s.SettingsH > 200)
            {
                var r = new Rectangle(_s.SettingsX, _s.SettingsY, _s.SettingsW, _s.SettingsH);
                bool visible = Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(r) &&
                    Rectangle.Intersect(sc.WorkingArea, r).Width >= 100 && Rectangle.Intersect(sc.WorkingArea, r).Height >= 60);
                if (visible)
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = r;
                    if (_s.SettingsMax) WindowState = FormWindowState.Maximized;
                    return;
                }
            }
            StartPosition = FormStartPosition.CenterScreen;
            Width = Math.Min(700, wa.Width - 40);
            Height = Math.Min(1000, wa.Height - 40);
        }

        void RememberBounds()
        {
            try
            {
                var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                _s.SettingsX = r.X; _s.SettingsY = r.Y; _s.SettingsW = r.Width; _s.SettingsH = r.Height;
                _s.SettingsMax = WindowState == FormWindowState.Maximized;
            }
            catch { }
        }

        static string SlotTitle(SlotSettings sl)
        {
            switch (sl.Kind)
            {
                case MeterKind.Ses: return "Ses";
                case MeterKind.Indirme: return "İndirme";
                default: return "Yükleme";
            }
        }

        static TabPage Page(string title, object obj, out PropertyGrid grid)
        {
            var page = new TabPage(title);
            grid = new PropertyGrid
            {
                Dock = DockStyle.Fill,
                SelectedObject = obj,
                PropertySort = PropertySort.Categorized,
                ToolbarVisible = false,
                HelpVisible = true
            };
            page.Controls.Add(grid);
            return page;
        }

        void ApplyLanguage()
        {
            Text = UiText.T("Taskbar Meter – Ayarlar", _s);
            _languageLabel.Text = UiText.T("Dil", _s) + ":";
            _bPreset.Text = UiText.T("Ön ayarlar ▾", _s);
            _bExport.Text = UiText.T("Dışa aktar...", _s);
            _bImport.Text = UiText.T("İçe aktar...", _s);
            _bReset.Text = UiText.T("Varsayılana dön", _s);
            _picNote.Text = UiText.T("Önizleme için bant görünür olmalı", _s);
            _tabs.TabPages[0].Text = UiText.T("Genel", _s);
            for (int i = 0; i < _slotGrids.Length; i++) _tabs.TabPages[i + 1].Text = UiText.T(SlotTitle(_s.Slots[i]), _s);
            foreach (var grid in new[] { _generalGrid }.Concat(_slotGrids)) { object selected = grid.SelectedObject; grid.SelectedObject = null; grid.SelectedObject = selected; grid.Refresh(); }
        }

        void Changed()
        {
            if (_changed != null) _changed();
            _s.SaveSoon();
            UpdatePreview();
        }

        void UpdatePreview()
        {
            try
            {
                float scale = 2f;
                // önizleme kutusuna sığmıyorsa küçült
                double cw = _s.ContentWidth();
                if (cw * scale > _pic.Width - 16) scale = (float)Math.Max(1.0, (_pic.Width - 16) / cw);
                var bmp = _preview == null ? null : _preview(scale);
                if (bmp != null) { var c = CropToContent(bmp, 12); if (!ReferenceEquals(c, bmp)) { bmp.Dispose(); bmp = c; } }
                var old = _pic.Image;
                _pic.SizeMode = bmp != null && (bmp.Width > _pic.Width || bmp.Height > _pic.Height) ? PictureBoxSizeMode.Zoom : PictureBoxSizeMode.CenterImage;
                _pic.Image = bmp;
                if (old != null) old.Dispose();
                _picNote.Visible = bmp == null;
                _pic.Visible = bmp != null;
            }
            catch (Exception ex) { Log.Write("Önizleme güncellenemedi: " + ex.Message); }
        }

        /// <summary>Arka plan renginden farklı piksellerin sınırına (kenar boşluğu pad) kırpar; böylece bant önizlemede ortalanır.</summary>
        static Bitmap CropToContent(Bitmap bmp, int pad)
        {
            int w = bmp.Width, h = bmp.Height;
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            int minX = w, minY = h, maxX = -1, maxY = -1;
            try
            {
                int stride = data.Stride;
                var buf = new byte[Math.Abs(stride) * h];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                int bg = BitConverter.ToInt32(buf, 0);
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int px = BitConverter.ToInt32(buf, row + x * 4);
                        if (px == bg) continue;
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                }
            }
            finally { bmp.UnlockBits(data); }
            if (maxX < 0) return bmp;
            var r = Rectangle.Intersect(new Rectangle(0, 0, w, h), Rectangle.FromLTRB(minX - pad, minY - pad, maxX + 1 + pad, maxY + 1 + pad));
            if (r.Width < 4 || r.Height < 4) return bmp;
            return bmp.Clone(r, bmp.PixelFormat);
        }

        /// <summary>Ayarlar dışarıdan (ön ayar, içe aktarma) değişti: tabloları ve bandı yenile.</summary>
        void Applied()
        {
            for (int i = 0; i < _slotGrids.Length && i < _s.Slots.Length; i++)
            {
                _slotGrids[i].SelectedObject = null;
                _slotGrids[i].SelectedObject = _s.Slots[i];
            }
            Changed();
        }

        // ---------- ön ayarlar ----------

        void BuildPresetMenu()
        {
            _presetMenu.Items.Clear();
            string[] files = new string[0];
            try { if (Directory.Exists(AppSettings.PresetDir)) files = Directory.GetFiles(AppSettings.PresetDir, "*.xml"); } catch { }
            Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);

            if (files.Length == 0)
            {
                var none = new ToolStripMenuItem(UiText.T("(kayıtlı ön ayar yok)", _s)) { Enabled = false };
                _presetMenu.Items.Add(none);
            }
            foreach (var f in files)
            {
                string file = f;
                string name = Path.GetFileNameWithoutExtension(file);
                var item = new ToolStripMenuItem(name);
                item.Click += (_, __) => ApplyFile(file);
                var del = new ToolStripMenuItem(UiText.T("Sil", _s));
                del.Click += (_, __) =>
                {
                    if (MessageBox.Show(this, "\"" + name + "\" " + UiText.T("ön ayarı silinsin mi?", _s), UiText.T("Ön ayar sil", _s),
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try { File.Delete(file); } catch (Exception ex) { Log.Write("Ön ayar silinemedi: " + ex.Message); }
                };
                item.DropDownItems.Add(del);
                _presetMenu.Items.Add(item);
            }
            _presetMenu.Items.Add(new ToolStripSeparator());
            var save = new ToolStripMenuItem(UiText.T("Geçerli görünümü ön ayar olarak kaydet...", _s));
            save.Click += (_, __) => SavePreset();
            _presetMenu.Items.Add(save);
        }

        void SavePreset()
        {
            string name = AskName(UiText.T("Ön ayar adı:", _s), UiText.T("Ön ayar kaydet", _s));
            if (string.IsNullOrWhiteSpace(name)) return;
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim();
            try
            {
                string path = Path.Combine(AppSettings.PresetDir, name + ".xml");
                if (File.Exists(path) && MessageBox.Show(this, "\"" + name + "\" " + UiText.T("zaten var. Üzerine yazılsın mı?", _s), UiText.T("Ön ayar kaydet", _s),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _s.WriteFile(path);
            }
            catch (Exception ex) { MessageBox.Show(this, UiText.T("Kaydedilemedi: ", _s) + ex.Message, UiText.T("Ön ayar kaydet", _s)); }
        }

        void ApplyFile(string path)
        {
            try
            {
                var src = AppSettings.ReadFile(path);
                if (src == null) { MessageBox.Show(this, UiText.T("Bu dosya geçerli bir ayar dosyası değil ya da başka bir sürümden.", _s), UiText.T("Ayarlar", _s)); return; }
                _s.ApplyLook(src);
                Applied();
            }
            catch (Exception ex) { MessageBox.Show(this, UiText.T("Okunamadı: ", _s) + ex.Message, UiText.T("Ayarlar", _s)); }
        }

        // ---------- dışa / içe aktarma, sıfırlama ----------

        void Export()
        {
            using (var dlg = new SaveFileDialog { Title = UiText.T("Ayarları dışa aktar", _s), Filter = UiText.T("Ayar dosyası (*.xml)|*.xml", _s), FileName = "TaskbarMeter-ayarlar.xml" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { _s.WriteFile(dlg.FileName); }
                catch (Exception ex) { MessageBox.Show(this, UiText.T("Dışa aktarılamadı: ", _s) + ex.Message, UiText.T("Ayarlar", _s)); }
            }
        }

        void Import()
        {
            using (var dlg = new OpenFileDialog { Title = UiText.T("Ayarları içe aktar", _s), Filter = UiText.T("Ayar dosyası (*.xml)|*.xml", _s) })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ApplyFile(dlg.FileName);
            }
        }

        void ResetDefaults()
        {
            if (MessageBox.Show(this, UiText.T("Görünüm ayarları varsayılana döndürülsün mü? (Ses cihazı, ağ bağdaştırıcısı ve ölçüm aralığı korunur.)", _s),
                    UiText.T("Varsayılana dön", _s), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _s.ApplyLook(new AppSettings());
            Applied();
        }

        // ---------- küçük ad penceresi ----------

        string AskName(string prompt, string title)
        {
            using (var f = new Form
            {
                Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, ClientSize = new Size(320, 90), TopMost = true
            })
            {
                var lb = new Label { Text = prompt, Left = 10, Top = 10, AutoSize = true };
                var tb = new TextBox { Left = 10, Top = 32, Width = 300 };
                var ok = new Button { Text = UiText.T("Tamam", _s), Left = 154, Top = 58, Width = 75, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = UiText.T("İptal", _s), Left = 235, Top = 58, Width = 75, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { lb, tb, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
            }
        }
    }
}
