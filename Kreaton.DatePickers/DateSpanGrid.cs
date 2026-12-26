using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Kreaton.DatePickers;

/// <summary>
/// The clickable part of the picker: years on top, newest first, the months of the active year below,
/// and the days of the active month at the bottom.
///
/// The selection always runs from an anchor to a head. A click sets both; dragging, Shift+click
/// and Shift+arrow move only the head. The months and days shown belong to the head.
/// </summary>
public sealed class DateSpanGrid : FrameworkElement
{
    private sealed record Cell(Rect Bounds, DateSpan Span, SpanUnit Unit, string Text);

    private const double Gutter = 52, Gap = 8;

    private readonly List<Cell> _cells = [];
    private readonly HashSet<(int Year, int Month, int Day)> _used = [];
    private DateSpan _anchor, _head;
    private Cell? _hover;
    private SpanUnit? _dragUnit;
    private int _wheel;
    private double _row, _monthTop, _dayTop;

    // ---- Properties --------------------------------------------------------

    /// <summary>The selected range, or null for none. Values outside the offered years are cut to fit.</summary>
    public static readonly DependencyProperty SpanProperty = DependencyProperty.Register(
        nameof(Span), typeof(DateSpan?), typeof(DateSpanGrid),
        new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((DateSpanGrid)d).OnSpanChanged(),
            (d, value) => value is DateSpan span ? Fit(span, ((DateSpanGrid)d).MinYear, ((DateSpanGrid)d).MaxYear) : null));

    /// <summary>Raised when the user picks something, also if it was selected already.</summary>
    public event EventHandler? Picked;

    public static readonly DependencyProperty MinYearProperty = DependencyProperty.Register(
        nameof(MinYear), typeof(int), typeof(DateSpanGrid),
        new FrameworkPropertyMetadata(DateTime.Today.Year - 29, FrameworkPropertyMetadataOptions.AffectsRender, OnYearsChanged),
        IsYear);

    public static readonly DependencyProperty MaxYearProperty = DependencyProperty.Register(
        nameof(MaxYear), typeof(int), typeof(DateSpanGrid),
        new FrameworkPropertyMetadata(DateTime.Today.Year, FrameworkPropertyMetadataOptions.AffectsRender, OnYearsChanged),
        IsYear);

    /// <summary>Periods without any of these dates are drawn dimmed. Null turns that off.</summary>
    public static readonly DependencyProperty UsedDatesProperty = DependencyProperty.Register(
        nameof(UsedDates), typeof(IEnumerable<DateOnly>), typeof(DateSpanGrid),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((DateSpanGrid)d).IndexUsedDates()));

    public DateSpan? Span { get => (DateSpan?)GetValue(SpanProperty); set => SetValue(SpanProperty, value); }
    public int MinYear { get => (int)GetValue(MinYearProperty); set => SetValue(MinYearProperty, value); }
    public int MaxYear { get => (int)GetValue(MaxYearProperty); set => SetValue(MaxYearProperty, value); }

    public IEnumerable<DateOnly>? UsedDates
    {
        get => (IEnumerable<DateOnly>?)GetValue(UsedDatesProperty);
        set => SetValue(UsedDatesProperty, value);
    }

    public DateSpanGrid()
    {
        Focusable = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); // crisp tiles at any DPI; text is unaffected
        OnSpanChanged();
    }

    private static bool IsYear(object value) => value is int and >= 1 and <= 9999;

    private static void OnYearsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        d.CoerceValue(SpanProperty);
        ((DateSpanGrid)d).OnSpanChanged();
    }

    public bool InRange(DateSpan span) => span.From.Year >= MinYear && span.To.Year <= MaxYear;

    internal static DateSpan Fit(DateSpan span, int minYear, int maxYear)
    {
        if (minYear > maxYear) return span;
        if (span.To.Year < minYear) return DateSpan.Year(minYear);
        if (span.From.Year > maxYear) return DateSpan.Year(maxYear);
        DateOnly first = new(minYear, 1, 1), last = new(maxYear, 12, 31);
        return new(span.From < first ? first : span.From, span.To > last ? last : span.To);
    }

    private void OnSpanChanged()
    {
        if (Span is not { } span)
        {
            _anchor = _head = DateSpan.Year(MaxYear); // whose months to show
            AutomationProperties.SetName(this, "Date range, none selected");
            return;
        }
        if (_anchor.Union(_head) != span)
        {
            // Set from outside: anchor on the first unit, head on the last.
            _anchor = DateSpan.Containing(span.From, span.Unit);
            _head = DateSpan.Containing(span.To, span.Unit);
        }
        AutomationProperties.SetName(this, $"Date range {span}");
    }

    private void Apply(DateSpan anchor, DateSpan head)
    {
        (_anchor, _head) = (anchor, head);
        SetCurrentValue(SpanProperty, anchor.Union(head));
        InvalidateVisual(); // the head can change while the span stays the same
        Picked?.Invoke(this, EventArgs.Empty);
    }

    private void Select(DateSpan? span)
    {
        if (span is { } s && InRange(s))
            Apply(DateSpan.Containing(s.From, s.Unit), DateSpan.Containing(s.To, s.Unit));
    }

    private void IndexUsedDates()
    {
        _used.Clear();
        foreach (var d in UsedDates ?? [])
        {
            _used.Add((d.Year, 0, 0));
            _used.Add((d.Year, d.Month, 0));
            _used.Add((d.Year, d.Month, d.Day));
        }
    }

    // ---- Layout ------------------------------------------------------------

    private int YearRows => (MaxYear - MinYear) / 10 + 1;

    protected override Size MeasureOverride(Size available)
    {
        // One row per ten years, one for months and two for days, with a gap between the groups.
        double height = Math.Max(1, YearRows + 3) * 30 + 2 * Gap;
        return new(Math.Min(available.Width, 580), Math.Min(available.Height, height));
    }

    private void BuildCells()
    {
        _cells.Clear();
        if (MinYear > MaxYear || ActualWidth <= Gutter) return;

        _row = Math.Max(1, Math.Floor((ActualHeight - 2 * Gap) / (YearRows + 3)));
        _monthTop = YearRows * _row + Gap;
        _dayTop = _monthTop + _row + Gap;

        // Months and days leave room on the left for the year and month they belong to.
        Rect At(int column, int columns, double top, double left = Gutter) => new(
            new Point(left + Math.Floor((ActualWidth - left) * column / columns), top),
            new Point(left + Math.Floor((ActualWidth - left) * (column + 1) / columns), top + _row));

        // Newest first, ten to a row.
        for (int i = 0; i <= MaxYear - MinYear; i++)
            _cells.Add(new(At(i % 10, 10, i / 10 * _row, left: 0),
                DateSpan.Year(MaxYear - i), SpanUnit.Year, Number(MaxYear - i)));

        int activeYear = _head.To.Year, activeMonth = _head.To.Month;
        for (int month = 1; month <= 12; month++)
            _cells.Add(new(At(month - 1, 12, _monthTop), DateSpan.Month(activeYear, month), SpanUnit.Month, MonthName(month)));

        if (_head.Unit == SpanUnit.Year) return;
        for (int day = 1; day <= DateTime.DaysInMonth(activeYear, activeMonth); day++)
            _cells.Add(new(At((day - 1) % 16, 16, _dayTop + (day - 1) / 16 * _row),
                DateSpan.Day(new(activeYear, activeMonth, day)), SpanUnit.Day, Number(day)));
    }

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string MonthName(int month) =>
        CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(month).TrimEnd('.');

    // ---- Drawing -----------------------------------------------------------

    protected override void OnRender(DrawingContext dc)
    {
        BuildCells();

        Color back = BackColor, text = TextColor, accent = Themed("AccentFillColorDefaultBrush", SystemColors.HighlightColor);
        Brush textBrush = Fill(text), dimmed = Fill(Blend(text, back, 0.42)), label = Fill(Blend(text, back, 0.65));
        Brush solidText = Fill(Themed("TextOnAccentFillColorPrimaryBrush", SystemColors.HighlightTextColor)), solid = Fill(accent);
        Brush tint = Fill(Blend(accent, back, 0.22)), hover = Fill(Blend(accent, back, 0.12)), plain = Fill(Blend(text, back, 0.04));
        var outline = new Pen(solid, 2);
        var span = Span;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // makes the gaps catch the mouse

        foreach (var cell in _cells)
        {
            // Solid: the units picked. Tint: covered by them. Outline: only partly covered.
            bool full = span?.Contains(cell.Span) == true, partial = !full && span?.Overlaps(cell.Span) == true;
            bool picked = full && cell.Unit == span?.Unit;
            var box = Rect.Inflate(cell.Bounds, -1, -1);
            dc.DrawRectangle(picked ? solid : full ? tint : cell == _hover ? hover : plain, null, box);
            if (partial) dc.DrawRectangle(null, outline, Rect.Inflate(box, -1, -1));

            bool empty = UsedDates is not null && !_used.Contains(UsageKey(cell));
            var brush = picked ? solidText : empty ? dimmed : textBrush;
            var line = Line(cell.Text, brush, FontWeights.Normal);
            dc.DrawText(line, new Point(box.X + (box.Width - line.Width) / 2, box.Y + (box.Height - line.Height) / 2));
        }

        void Label(string s, double x, double top, Brush brush, FontWeight weight)
        {
            var line = Line(s, brush, weight);
            dc.DrawText(line, new Point(x, top + (_row - line.Height) / 2));
        }

        Label(Number(_head.To.Year), 2, _monthTop, textBrush, FontWeights.SemiBold);
        if (_head.Unit == SpanUnit.Year) Label("Pick a month to see its days", Gutter + 2, _dayTop, label, FontWeights.Normal);
        else Label(MonthName(_head.To.Month), 2, _dayTop, textBrush, FontWeights.SemiBold);
    }

    private FormattedText Line(string s, Brush brush, FontWeight weight) => new(
        s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, weight, FontStretches.Normal),
        TextElement.GetFontSize(this), brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static (int, int, int) UsageKey(Cell c) => c.Unit switch
    {
        SpanUnit.Year => (c.Span.From.Year, 0, 0),
        SpanUnit.Month => (c.Span.From.Year, c.Span.From.Month, 0),
        _ => (c.Span.From.Year, c.Span.From.Month, c.Span.From.Day),
    };

    internal Color BackColor => Themed("SolidBackgroundFillColorBaseBrush", SystemColors.WindowColor);
    internal Color TextColor => Themed("TextFillColorPrimaryBrush", SystemColors.WindowTextColor);
    internal Color LineColor => Blend(TextColor, BackColor, 0.25);

    /// <summary>A color of the Fluent theme, light or dark, or the classic system color without that theme.</summary>
    private Color Themed(string key, Color classic) => TryFindResource(key) is SolidColorBrush brush ? brush.Color : classic;

    private static SolidColorBrush Fill(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Blend(Color over, Color under, double amount)
    {
        amount *= over.A / 255.0; // the Fluent text colors are translucent
        return Color.FromRgb(
            (byte)(over.R * amount + under.R * (1 - amount)),
            (byte)(over.G * amount + under.G * (1 - amount)),
            (byte)(over.B * amount + under.B * (1 - amount)));
    }

    // ---- Mouse -------------------------------------------------------------

    private Cell? CellAt(Point p) => _cells.Find(c => c.Bounds.Contains(p));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        e.Handled = true;
        if (CellAt(e.GetPosition(this)) is not { } cell) return;
        if (CaptureMouse()) _dragUnit = cell.Unit;
        Apply(Span is not null && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? _anchor : cell.Span, cell.Span);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (_dragUnit is { } unit)
        {
            // While dragging, follow the nearest cell of the kind that was pressed.
            var cell = _cells.Where(c => c.Unit == unit).MinBy(c => Distance(c.Bounds, p));
            if (cell is not null && cell.Span != _head) Apply(_anchor, cell.Span);
            return;
        }
        SetHover(CellAt(p));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragUnit = null;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(null);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        e.Handled = true;
        _wheel += e.Delta; // touchpads send fractions of a notch
        int notches = _wheel / Mouse.MouseWheelDeltaForOneLine;
        _wheel -= notches * Mouse.MouseWheelDeltaForOneLine;
        if (notches != 0) Step(-notches * Direction(Span?.Unit));
    }

    private void SetHover(Cell? cell)
    {
        if (cell == _hover) return;
        _hover = cell;
        Cursor = cell is null ? null : Cursors.Hand;
        InvalidateVisual();
    }

    private static double Distance(Rect r, Point p)
    {
        double dx = Math.Max(Math.Max(r.Left - p.X, 0), p.X - r.Right);
        double dy = Math.Max(Math.Max(r.Top - p.Y, 0), p.Y - r.Bottom);
        return dx * dx + dy * dy;
    }

    // ---- Keyboard ----------------------------------------------------------

    /// <summary>Moves the selection by its own length: next year, next month, next quarter.</summary>
    public void Step(int count) => Select(Span is { } span ? span.Step(count) : _head);

    /// <summary>Right and down lead to later months and days, but to earlier years, since those run newest first.</summary>
    private static int Direction(SpanUnit? unit) => unit == SpanUnit.Year ? -1 : 1;

    private void Extend(int count, bool large)
    {
        count *= Direction(_head.Unit);
        var next = large ? _head.StepLarge(count) : _head.Step(count);
        if (next is { } head && InRange(head)) Apply(_anchor, head);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;
        e.Handled = true;
        var unit = _anchor.Union(_head).Unit;
        switch (e.Key)
        {
            case Key.Left or Key.Right or Key.Up or Key.Down:
                int count = e.Key is Key.Left or Key.Up ? -1 : 1;
                bool large = e.Key is Key.Up or Key.Down;
                if (Span is not { } span) Select(_head);
                else if (Keyboard.Modifiers == ModifierKeys.Shift) Extend(count, large);
                else Select(large ? span.StepLarge(count * Direction(unit)) : span.Step(count * Direction(unit)));
                break;
            case Key.PageDown when unit != SpanUnit.Day:
                Select(DateSpan.Containing(_head.From, unit - 1));
                break;
            case Key.PageUp when unit != SpanUnit.Year:
                Select(DateSpan.Containing(_head.To, unit + 1));
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
