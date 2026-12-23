using System.Drawing.Drawing2D;

namespace PmSchedule.Desktop.UI;

internal sealed record TourStep(
    string Title,
    string Body,
    Func<Rectangle?> GetTargetBoundsInHost,
    Action? OnBeforeShow = null);

/// <summary>
/// Интерактивный визуальный тур по программе для новых сотрудников учебной части.
/// Реализован как дочернее прозрачное окно поверх главного окна (<see cref="TransparencyKey"/>),
/// чтобы живое меню, вкладки и таблицы оставались полностью видимыми.
/// </summary>
internal sealed class OnboardingTourOverlay : Form
{
    private static readonly Color TransparentMask = Color.Fuchsia;

    private readonly Form _hostForm;
    private readonly IReadOnlyList<TourStep> _steps;
    private readonly Action<bool> _onFinish;
    private int _stepIndex;

    private readonly Panel _card = new()
    {
        Width = 430,
        AutoSize = true,
        Padding = new Padding(16, 14, 16, 14),
        BackColor = Color.White
    };
    private readonly Label _stepLabel = new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
        ForeColor = UiTheme.InfoFill
    };
    private readonly Label _titleLabel = new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", 11F, FontStyle.Bold),
        ForeColor = UiTheme.TextPrimary,
        Margin = new Padding(0, 4, 0, 6),
        MaximumSize = new Size(392, 0)
    };
    private readonly Label _bodyLabel = new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", 9.5F),
        ForeColor = UiTheme.TextMuted,
        Margin = new Padding(0, 0, 0, 10),
        MaximumSize = new Size(392, 0)
    };
    private readonly CheckBox _dontShowCheck = new()
    {
        Text = "Больше не показывать при запуске",
        AutoSize = true,
        Checked = true,
        Margin = new Padding(0, 4, 0, 8)
    };
    private readonly Button _prevBtn = new() { Text = "← Назад", Width = 92, Height = 30, Margin = new Padding(6, 0, 0, 0) };
    private readonly Button _nextBtn = new() { Text = "Далее →", Width = 110, Height = 30, Margin = new Padding(6, 0, 0, 0) };
    private readonly Button _closeBtn = new() { Text = "Закрыть", Width = 90, Height = 30, Margin = new Padding(0) };

    private Rectangle? _targetRect;
    private bool _finished;

    public OnboardingTourOverlay(Form hostForm, IReadOnlyList<TourStep> steps, Action<bool> onFinish)
    {
        _hostForm = hostForm;
        _steps = steps;
        _onFinish = onFinish;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.Font;
        KeyPreview = true;
        BackColor = TransparentMask;
        TransparencyKey = TransparentMask;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

        BuildCard();
        SyncBoundsWithHost();

        _hostForm.LocationChanged += OnHostChanged;
        _hostForm.SizeChanged += OnHostChanged;
        _hostForm.FormClosed += OnHostClosed;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Finish();
            }
        };

        ShowStep(0);
    }

    private void BuildCard()
    {
        _card.Paint += (_, e) =>
        {
            using var outerShadow = new Pen(Color.FromArgb(190, 202, 220), 1f);
            e.Graphics.DrawRectangle(outerShadow, 0, 0, _card.Width - 1, _card.Height - 1);
            using var pen = new Pen(UiTheme.InfoFill, 2f);
            e.Graphics.DrawRectangle(pen, 1, 1, _card.Width - 3, _card.Height - 3);
        };

        UiTheme.StyleButton(_prevBtn, UiTone.Neutral);
        UiTheme.StyleButton(_nextBtn, UiTone.Primary, bold: true);
        UiTheme.StyleButton(_closeBtn, UiTone.Neutral);

        _prevBtn.Click += (_, _) => { if (_stepIndex > 0) ShowStep(_stepIndex - 1); };
        _nextBtn.Click += (_, _) =>
        {
            if (_stepIndex + 1 < _steps.Count)
            {
                ShowStep(_stepIndex + 1);
            }
            else
            {
                Finish();
            }
        };
        _closeBtn.Click += (_, _) => Finish();

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.White
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 5; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var btnRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0, 2, 0, 0)
        };
        btnRow.Controls.Add(_nextBtn);
        btnRow.Controls.Add(_prevBtn);
        btnRow.Controls.Add(_closeBtn);

        layout.Controls.Add(_stepLabel, 0, 0);
        layout.Controls.Add(_titleLabel, 0, 1);
        layout.Controls.Add(_bodyLabel, 0, 2);
        layout.Controls.Add(_dontShowCheck, 0, 3);
        layout.Controls.Add(btnRow, 0, 4);

        _card.Controls.Add(layout);
        Controls.Add(_card);
    }

    private void SyncBoundsWithHost()
    {
        if (_hostForm.IsDisposed)
        {
            return;
        }

        if (_hostForm.WindowState == FormWindowState.Minimized)
        {
            if (Visible) Hide();
            return;
        }

        var origin = _hostForm.PointToScreen(Point.Empty);
        var size = _hostForm.ClientSize;
        if (size.Width > 0 && size.Height > 0)
        {
            Bounds = new Rectangle(origin, size);
        }
    }

    private void OnHostChanged(object? sender, EventArgs e)
    {
        if (_finished || IsDisposed)
        {
            return;
        }

        SyncBoundsWithHost();
        if (_hostForm.WindowState != FormWindowState.Minimized && !Visible)
        {
            Show(_hostForm);
        }

        UpdateTargetAndLayout();
    }

    private void OnHostClosed(object? sender, FormClosedEventArgs e)
    {
        if (!_finished && !IsDisposed)
        {
            Close();
        }
    }

    private void ShowStep(int index)
    {
        _stepIndex = Math.Clamp(index, 0, Math.Max(0, _steps.Count - 1));
        var step = _steps[_stepIndex];
        step.OnBeforeShow?.Invoke();

        _stepLabel.Text = $"Шаг {_stepIndex + 1} из {_steps.Count} · Краткое обучение";
        _titleLabel.Text = step.Title;
        _bodyLabel.Text = step.Body;
        _prevBtn.Enabled = _stepIndex > 0;
        _nextBtn.Text = _stepIndex + 1 >= _steps.Count ? "Готово ✓" : "Далее →";

        UpdateTargetAndLayout();
    }

    private void UpdateTargetAndLayout()
    {
        if (_steps.Count == 0)
        {
            return;
        }

        _targetRect = _steps[_stepIndex].GetTargetBoundsInHost();
        if (_targetRect.HasValue)
        {
            var r = _targetRect.Value;
            r.Inflate(5, 4);
            _targetRect = r;
        }

        PositionCard();
        Invalidate();
    }

    private void PositionCard()
    {
        var w = Math.Max(420, Width);
        var h = Math.Max(260, Height);
        _card.PerformLayout();
        var cardSize = _card.PreferredSize;

        if (!_targetRect.HasValue)
        {
            _card.Location = new Point((w - cardSize.Width) / 2, (h - cardSize.Height) / 2);
            return;
        }

        var t = _targetRect.Value;
        var margin = 28;
        var x = Math.Clamp(t.Left, 18, Math.Max(18, w - cardSize.Width - 18));
        var y = t.Bottom + margin + cardSize.Height <= h - 18
            ? t.Bottom + margin
            : Math.Max(18, t.Top - margin - cardSize.Height);

        if (y < t.Bottom && y + cardSize.Height > t.Top && t.Right + margin + cardSize.Width <= w - 18)
        {
            x = t.Right + margin;
            y = Math.Clamp(t.Top, 18, Math.Max(18, h - cardSize.Height - 18));
        }

        _card.Location = new Point(x, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;

        if (!_targetRect.HasValue)
        {
            return;
        }

        var t = _targetRect.Value;
        using (var outerPen = new Pen(UiTheme.WarningFill, 4f))
        {
            g.DrawRectangle(outerPen, t);
        }

        var innerRect = Rectangle.Inflate(t, -2, -2);
        using (var innerPen = new Pen(UiTheme.PrimaryFill, 2f))
        {
            g.DrawRectangle(innerPen, innerRect);
        }

        // Sharp orthogonal connector arrow from card to target (no anti-aliased Magenta fringes)
        var cardBounds = _card.Bounds;
        var startX = Math.Clamp(t.Left + t.Width / 2, cardBounds.Left + 24, cardBounds.Right - 24);
        var targetIsAbove = cardBounds.Top > t.Bottom;
        var startY = targetIsAbove ? cardBounds.Top - 2 : cardBounds.Bottom + 2;
        var endX = t.Left + t.Width / 2;
        var endY = targetIsAbove ? t.Bottom + 6 : Math.Max(4, t.Top - 6);
        var midY = (startY + endY) / 2;

        using (var arrowPen = new Pen(UiTheme.WarningFill, 3f))
        {
            g.DrawLine(arrowPen, startX, startY, startX, midY);
            g.DrawLine(arrowPen, startX, midY, endX, midY);
            g.DrawLine(arrowPen, endX, midY, endX, endY);
        }

        Point[] arrowHead = targetIsAbove
            ? [new Point(endX, endY - 5), new Point(endX - 6, endY + 5), new Point(endX + 6, endY + 5)]
            : [new Point(endX, endY + 5), new Point(endX - 6, endY - 5), new Point(endX + 6, endY - 5)];
        using var arrowBrush = new SolidBrush(UiTheme.WarningFill);
        g.FillPolygon(arrowBrush, arrowHead);
    }

    private void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        var completed = _dontShowCheck.Checked;
        DetachHost();
        Close();
        Dispose();
        _onFinish(completed);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        DetachHost();
        base.OnFormClosed(e);
    }

    private void DetachHost()
    {
        _hostForm.LocationChanged -= OnHostChanged;
        _hostForm.SizeChanged -= OnHostChanged;
        _hostForm.FormClosed -= OnHostClosed;
    }
}
