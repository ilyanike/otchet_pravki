namespace PmSchedule.Desktop.UI;

internal enum UiTone
{
    Neutral,
    Primary,
    Warning,
    Danger,
    Info
}

/// <summary>
/// Единая семантическая палитра и стилизация элементов интерфейса:
/// зелёный — разрешено/готово, жёлтый — предупреждение/внимание, красный — запрет/конфликт, голубой — поток ЭИОС.
/// </summary>
internal static class UiTheme
{
    public static readonly Color SurfaceBg = Color.FromArgb(244, 246, 249);
    public static readonly Color CardBg = Color.White;
    public static readonly Color BorderColor = Color.FromArgb(214, 220, 229);

    public static readonly Color AllowedBg = Color.FromArgb(230, 246, 234);
    public static readonly Color AllowedFg = Color.FromArgb(21, 101, 46);
    public static readonly Color PrimaryFill = Color.FromArgb(30, 126, 52);

    public static readonly Color WarningBg = Color.FromArgb(255, 247, 214);
    public static readonly Color WarningFg = Color.FromArgb(138, 90, 0);
    public static readonly Color WarningFill = Color.FromArgb(217, 119, 6);

    public static readonly Color ErrorBg = Color.FromArgb(253, 230, 232);
    public static readonly Color ErrorFg = Color.FromArgb(166, 27, 36);
    public static readonly Color DangerFill = Color.FromArgb(198, 40, 40);

    public static readonly Color StreamBg = Color.FromArgb(229, 241, 255);
    public static readonly Color StreamFg = Color.FromArgb(25, 86, 150);
    public static readonly Color InfoFill = Color.FromArgb(37, 99, 166);

    public static readonly Color TextPrimary = Color.FromArgb(31, 41, 55);
    public static readonly Color TextMuted = Color.FromArgb(90, 101, 117);
    public static readonly Color GridHeaderBg = Color.FromArgb(235, 240, 247);
    public static readonly Color GridSelectionBg = Color.FromArgb(214, 232, 252);

    public static Color SelectionBg { get; internal set; }

    public static void StyleButton(Button button, UiTone tone = UiTone.Neutral, bool bold = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.Cursor = Cursors.Hand;
        button.Font = bold
            ? new Font(button.Font.FontFamily, button.Font.Size, FontStyle.Bold)
            : new Font(button.Font.FontFamily, button.Font.Size, FontStyle.Regular);

        switch (tone)
        {
            case UiTone.Primary:
                button.BackColor = PrimaryFill;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Color.FromArgb(22, 101, 40);
                button.FlatAppearance.BorderSize = 1;
                break;

            case UiTone.Warning:
                button.BackColor = WarningBg;
                button.ForeColor = WarningFg;
                button.FlatAppearance.BorderColor = Color.FromArgb(217, 160, 40);
                button.FlatAppearance.BorderSize = 1;
                break;

            case UiTone.Danger:
                button.BackColor = ErrorBg;
                button.ForeColor = ErrorFg;
                button.FlatAppearance.BorderColor = Color.FromArgb(220, 130, 136);
                button.FlatAppearance.BorderSize = 1;
                break;

            case UiTone.Info:
                button.BackColor = StreamBg;
                button.ForeColor = StreamFg;
                button.FlatAppearance.BorderColor = Color.FromArgb(150, 188, 228);
                button.FlatAppearance.BorderSize = 1;
                break;

            default:
                button.BackColor = Color.White;
                button.ForeColor = TextPrimary;
                button.FlatAppearance.BorderColor = BorderColor;
                button.FlatAppearance.BorderSize = 1;
                break;
        }
    }

    public static void StyleGrid(DataGridView grid)
    {
        grid.BackgroundColor = Color.White;
        grid.BorderStyle = BorderStyle.FixedSingle;
        grid.GridColor = Color.FromArgb(224, 229, 236);
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.ColumnHeadersDefaultCellStyle.BackColor = GridHeaderBg;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = TextPrimary;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        grid.ColumnHeadersHeight = 32;
        grid.DefaultCellStyle.ForeColor = TextPrimary;
        grid.DefaultCellStyle.SelectionBackColor = GridSelectionBg;
        grid.DefaultCellStyle.SelectionForeColor = TextPrimary;
        grid.RowHeadersDefaultCellStyle.BackColor = SurfaceBg;
        grid.RowHeadersDefaultCellStyle.ForeColor = TextMuted;
        grid.RowHeadersDefaultCellStyle.SelectionBackColor = GridSelectionBg;
        grid.RowHeadersDefaultCellStyle.SelectionForeColor = TextPrimary;
    }

    public static Label MakeLegendBadge(string caption, Color back, Color fore) => new()
    {
        Text = $" {caption} ",
        AutoSize = true,
        BackColor = back,
        ForeColor = fore,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
        Padding = new Padding(5, 2, 5, 2),
        Margin = new Padding(4, 3, 0, 0)
    };
}
