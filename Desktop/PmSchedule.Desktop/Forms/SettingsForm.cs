using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

/// <summary>
/// Настройки рабочих каталогов приложения.
/// </summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly TextBox _publishBox = new();
    private readonly TextBox _workingBox = new();

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;
        Text = "Настройки папок";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Font;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 205);
        Font = new Font("Segoe UI", 9.5F);

        _publishBox.Text = settings.DefaultPublishFolder;
        _workingBox.Text = settings.LastWorkingPath;

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(14) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));

        void Row(string label, TextBox box, EventHandler pick)
        {
            var r = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 6) }, 0, r);
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 4, 6, 4);
            table.Controls.Add(box, 1, r);
            var btn = new Button { Text = "Выбрать…", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
            btn.Click += pick;
            table.Controls.Add(btn, 2, r);
        }

        Row("Папка публикации:", _publishBox, (_, _) => PickFolder(_publishBox));
        Row("Последний рабочий пакет:", _workingBox, (_, _) => PickFolder(_workingBox));

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 52),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(14, 9, 14, 9),
            BackColor = UiTheme.SurfaceBg
        };
        var cancel = new Button { Text = "Отмена", Width = 100, Height = 30, Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var save = new Button { Text = "Сохранить", Width = 115, Height = 30, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(save, UiTone.Primary, bold: true);
        save.Click += (_, _) =>
        {
            _settings.DefaultPublishFolder = _publishBox.Text.Trim();
            _settings.LastWorkingPath = _workingBox.Text.Trim();
            _settings.Save();
            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.AddRange([save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        Controls.Add(table);
        Controls.Add(buttons);
    }

    private void PickFolder(TextBox target)
    {
        using var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(target.Text) ? target.Text : "" };
        if (d.ShowDialog(this) == DialogResult.OK)
        {
            target.Text = d.SelectedPath;
        }
    }
}
