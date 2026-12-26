using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Kreaton.DatePickers;

/// <summary>
/// Picks a date range in one control. One click on a year selects 1 January to 31 December;
/// months and days narrow it down from there. Typing works from anywhere in the control.
/// </summary>
public partial class DateSpanPicker : UserControl
{
    /// <summary>The selected range, cut to fit the years on offer. Binds two-way by default and updates while the user drags.</summary>
    public static readonly DependencyProperty SpanProperty = DependencyProperty.Register(
        nameof(Span), typeof(DateSpan), typeof(DateSpanPicker),
        new FrameworkPropertyMetadata(DateSpan.Year(DateTime.Today.Year),
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) =>
            {
                var picker = (DateSpanPicker)d;
                picker.ShowSpan();
                picker.SpanChanged?.Invoke(picker, EventArgs.Empty);
            },
            (d, value) => DateSpanGrid.Fit((DateSpan)value, ((DateSpanPicker)d).MinYear, ((DateSpanPicker)d).MaxYear)));

    /// <summary>First year on offer. By default 30 years are on offer.</summary>
    public static readonly DependencyProperty MinYearProperty = DependencyProperty.Register(
        nameof(MinYear), typeof(int), typeof(DateSpanPicker), new PropertyMetadata(DateTime.Today.Year - 29, OnYearsChanged));

    /// <summary>Last year on offer. Defaults to the current year.</summary>
    public static readonly DependencyProperty MaxYearProperty = DependencyProperty.Register(
        nameof(MaxYear), typeof(int), typeof(DateSpanPicker), new PropertyMetadata(DateTime.Today.Year, OnYearsChanged));

    /// <summary>Optional. Years, months and days that contain none of these dates are dimmed.</summary>
    public static readonly DependencyProperty UsedDatesProperty = DependencyProperty.Register(
        nameof(UsedDates), typeof(IEnumerable<DateOnly>), typeof(DateSpanPicker));

    private bool _editing;

    public event EventHandler? SpanChanged;

    public DateSpan Span { get => (DateSpan)GetValue(SpanProperty); set => SetValue(SpanProperty, value); }
    public int MinYear { get => (int)GetValue(MinYearProperty); set => SetValue(MinYearProperty, value); }
    public int MaxYear { get => (int)GetValue(MaxYearProperty); set => SetValue(MaxYearProperty, value); }

    public IEnumerable<DateOnly>? UsedDates
    {
        get => (IEnumerable<DateOnly>?)GetValue(UsedDatesProperty);
        set => SetValue(UsedDatesProperty, value);
    }

    public DateSpanPicker()
    {
        InitializeComponent();
        ShowSpan();
    }

    private static void OnYearsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        d.CoerceValue(SpanProperty);

    public void FocusGrid() => Tiles.Focus();

    private void OnPrevious(object sender, RoutedEventArgs e) => Tiles.Step(-1);
    private void OnNext(object sender, RoutedEventArgs e) => Tiles.Step(1);

    // ---- Typing ------------------------------------------------------------

    /// <summary>A digit typed on the grid starts a new entry in the text box.</summary>
    private void OnGridText(object sender, TextCompositionEventArgs e)
    {
        if (e.Text.Length != 1 || !char.IsAsciiDigit(e.Text[0])) return;
        e.Handled = true;
        Box.Focus();
        Box.Text = e.Text;
        Box.CaretIndex = Box.Text.Length;
    }

    private void OnBoxEntered(object sender, KeyboardFocusChangedEventArgs e) => Box.SelectAll();

    private void OnBoxPressed(object sender, MouseButtonEventArgs e)
    {
        // The first click selects everything, so that typing replaces it.
        if (Box.IsKeyboardFocusWithin) return;
        Box.Focus();
        e.Handled = true;
    }

    private void OnBoxLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_editing && !Commit()) ShowSpan();
    }

    private void OnTyped(object sender, TextChangedEventArgs e)
    {
        _editing = true;
        Info.Opacity = 1;
        if (Typed(out var span)) Info.Text = $"Enter: {span}";
        else if (DateSpan.TryParse(Box.Text, MaxYear, out _)) Info.Text = $"Only {MinYear}–{MaxYear}";
        else Info.Text = "2001   2001-03   2001-2005";
    }

    private void ShowSpan()
    {
        Box.Text = Span.ToString();
        _editing = false;
        Info.Opacity = 0.65;
        Info.Text = Span.Days == 1 ? "1 day" : $"{Span.Days:N0} days";
    }

    private bool Typed(out DateSpan span) => DateSpan.TryParse(Box.Text, MaxYear, out span) && Tiles.InRange(span);

    private bool Commit()
    {
        if (!Typed(out var span)) return false;
        SetCurrentValue(SpanProperty, span);
        ShowSpan();
        return true;
    }

    // Enter and Esc finish the typing first; only the next press reaches a dialog's OK and Cancel.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!_editing || !Box.IsKeyboardFocusWithin || e.Key is not (Key.Enter or Key.Escape)) return;
        e.Handled = true;
        if (e.Key == Key.Escape) ShowSpan();
        else if (!Commit()) return;
        Tiles.Focus();
    }
}
