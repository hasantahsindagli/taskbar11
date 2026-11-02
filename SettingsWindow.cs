using System;
using System.Windows.Forms;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Ayarlar penceresi. Her sekmede bir PropertyGrid var; değişiklikler anında araç çubuğuna yansır,
    /// pencere kapanınca dosyaya kaydedilir.
    /// </summary>
    public class SettingsForm : Form
    {
        public SettingsForm(AppSettings s, Action changed)
        {
            Text = "Taskbar Meter – Ayarlar";
            Width = 540;
            Height = 720;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(Page("Genel", s, changed));
            for (int i = 0; i < s.Slots.Length; i++)
                tabs.TabPages.Add(Page("Gösterge " + (i + 1), s.Slots[i], changed));
            Controls.Add(tabs);

            FormClosed += (_, __) => s.Save();
        }

        static TabPage Page(string title, object obj, Action changed)
        {
            var page = new TabPage(title);
            var grid = new PropertyGrid
            {
                Dock = DockStyle.Fill,
                SelectedObject = obj,
                PropertySort = PropertySort.Categorized,
                ToolbarVisible = false,
                HelpVisible = true
            };
            // Veri türü / bar / border açılıp kapanınca görünen seçenekleri yenile
            grid.PropertyValueChanged += (_, __) => { grid.Refresh(); changed?.Invoke(); };
            page.Controls.Add(grid);
            return page;
        }
    }
}
