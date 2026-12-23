using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

/// <summary>
/// Просмотр, проверка и восстановление резервных копий опубликованных пакетов.
/// </summary>
internal sealed class BackupManagerForm : Form
{
    private readonly TextBox _targetFolderBox = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = Color.White,
        RowHeadersVisible = false
    };

    public string? RestoredPath { get; private set; }
    public Dictionary<string, List<Dictionary<string, string>>>? RestoredPackage { get; private set; }

    public BackupManagerForm(string initialTargetFolder)
    {
        Text = "Резервные копии пакетов";
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(780, 450);
        MinimumSize = new Size(640, 360);
        Font = new Font("Segoe UI", 9.5F);

        _targetFolderBox.Text = initialTargetFolder;
        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Padding = new Padding(10, 8, 10, 8)
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var browse = new Button { Text = "Папка…", AutoSize = true, Margin = new Padding(6, 0, 0, 0) };
        browse.Click += (_, _) => BrowseFolder();
        var refresh = new Button { Text = "Обновить", AutoSize = true, Margin = new Padding(6, 0, 0, 0) };
        refresh.Click += (_, _) => LoadBackups();

        top.Controls.Add(new Label { Text = "Папка публикации:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) }, 0, 0);
        top.Controls.Add(_targetFolderBox, 1, 0);
        top.Controls.Add(browse, 2, 0);
        top.Controls.Add(refresh, 3, 0);

        _grid.Columns.Add("Name", "Папка резервной копии");
        _grid.Columns.Add("Created", "Создана");
        _grid.Columns.Add("Status", "Состояние проверки");
        _grid.Columns.Add("Path", "");
        _grid.Columns["Path"]!.Visible = false;

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 52),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(10, 9, 10, 9),
            BackColor = UiTheme.SurfaceBg
        };
        var close = new Button { Text = "Закрыть", Width = 100, Height = 30, Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(close, UiTone.Neutral);
        var restore = new Button { Text = "Восстановить выбранную", Width = 195, Height = 30, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(restore, UiTone.Primary, bold: true);
        restore.Click += (_, _) => RestoreSelected();
        var validate = new Button { Text = "Проверить копию", Width = 150, Height = 30, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(validate, UiTone.Info);
        validate.Click += (_, _) => ValidateSelected();
        bottom.Controls.AddRange([restore, validate, close]);
        CancelButton = close;

        Controls.Add(_grid);
        Controls.Add(top);
        Controls.Add(bottom);

        LoadBackups();
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog { SelectedPath = Directory.Exists(_targetFolderBox.Text) ? _targetFolderBox.Text : "" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _targetFolderBox.Text = dialog.SelectedPath;
        LoadBackups();
    }

    private void LoadBackups()
    {
        _grid.Rows.Clear();
        var target = _targetFolderBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        var full = Path.GetFullPath(target);
        var parent = Path.GetDirectoryName(full);
        var name = Path.GetFileName(full);
        if (parent is null || !Directory.Exists(parent))
        {
            return;
        }

        var prefix = "." + name + ".bak-";
        foreach (var dir in Directory.GetDirectories(parent, prefix + "*").OrderByDescending(x => x, StringComparer.Ordinal))
        {
            var info = new DirectoryInfo(dir);
            _grid.Rows.Add(info.Name, info.CreationTime.ToString("yyyy-MM-dd HH:mm:ss"), "Не проверялась", dir);
        }
    }

    private string? SelectedBackupPath()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            return null;
        }

        return Convert.ToString(_grid.SelectedRows[0].Cells["Path"].Value);
    }

    private void ValidateSelected()
    {
        var path = SelectedBackupPath();
        if (path is null)
        {
            return;
        }

        try
        {
            var pkg = PackageIO.Read(path);
            var issues = PackageValidator.Validate(pkg, requirePublishedAt: true);
            var errs = issues.Count(x => x.Severity == ValidationSeverity.Error);
            _grid.SelectedRows[0].Cells["Status"].Value = errs == 0
                ? $"OK (занятий: {pkg["Schedule"].Count})"
                : $"Ошибок: {errs}";
        }
        catch (Exception ex)
        {
            _grid.SelectedRows[0].Cells["Status"].Value = "Повреждена: " + ex.Message;
        }
    }

    private void RestoreSelected()
    {
        var backupPath = SelectedBackupPath();
        var target = _targetFolderBox.Text.Trim();
        if (backupPath is null || string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        try
        {
            var pkg = PackageIO.Read(backupPath);
            var errs = PackageValidator.Validate(pkg, requirePublishedAt: true)
                .Where(x => x.Severity == ValidationSeverity.Error)
                .ToArray();
            if (errs.Length > 0)
            {
                MessageBox.Show(this, $"Нельзя восстановить невалидную копию ({errs.Length} ошибок): {errs[0].Message}", "Восстановление", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (MessageBox.Show(this, $"Восстановить резервную копию в «{target}»? Текущая папка (если есть) будет сохранена как резервная копия.", "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            PackageIO.Publish(target, pkg);
            RestoredPath = target;
            RestoredPackage = pkg;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось восстановить резервную копию: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
