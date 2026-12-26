using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kreaton.DatePickers;

/// <summary>
/// A date range on one line, in place of two DatePickers. A click opens the year, month and day tiles;
/// typing works without opening them. <see cref="From"/> and <see cref="To"/> stand in for the two
/// SelectedDate properties: both days are included, and null means no limit at that end.
/// </summary>
public partial class DateSpanBox : UserControl
{
    private const string Help = "Click a year, then a month or day. Drag for several.";
    private const string Examples = "Type 2001, 2001-03, 2001-2005 or 2001-";

    public static readonly DependencyProperty FromProperty = DateProperty(nameof(From));
    public static readonly DependencyProperty ToProperty = DateProperty(nameof(To));

    private static readonly Regex OpenEnd = new(@"^(.*\d)\s*(?:-|–|—|\.{2,})$");
    private static readonly Regex OpenStart = new(@"^(?:-|–|—|\.{2,})\s*(\d.*)$");

    private bool _editing, _setting, _openOnRelease, _closeOnRelease;

    /// <summary>Raised once per change, also when both dates change.</summary>
    public event EventHandler? DatesChanged;

    public DateSpanBox()
    {
        InitializeComponent();
        Tiles.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) => _closeOnRelease = e.ClickCount == 2), true);
        IsKeyboardFocusWithinChanged += (_, _) => WatchEscape(IsKeyboardFocusWithin || DropDown.IsOpen);
        Unloaded += (_, _) => WatchEscape(false);
        Loaded += (_, _) => MakeRoomForButtons();
        ShowDates();
    }

    /// <summary>First day, or null for no limit. Binds two-way by default.</summary>
    public DateTime? From { get => (DateTime?)GetValue(FromProperty); set => SetValue(FromProperty, value); }

    /// <summary>Last day, or null for no limit. Binds two-way by default.</summary>
    public DateTime? To { get => (DateTime?)GetValue(ToProperty); set => SetValue(ToProperty, value); }

    /// <summary>First year in the list. By default the list has 30 years. Any other year can still be typed.</summary>
    public int MinYear { get => Tiles.MinYear; set => Tiles.MinYear = value; }

    /// <summary>Last year in the list. Defaults to the current year.</summary>
    public int MaxYear { get => Tiles.MaxYear; set => Tiles.MaxYear = value; }

    /// <summary>Optional. Years, months and days that contain none of these dates are dimmed.</summary>
    public IEnumerable<DateOnly>? UsedDates { get => Tiles.UsedDates; set => Tiles.UsedDates = value; }

    private static DependencyProperty DateProperty(string name) => DependencyProperty.Register(
        name, typeof(DateTime?), typeof(DateSpanBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((DateSpanBox)d).OnDateChanged(),
            (_, value) => (value as DateTime?)?.Date));

    /// <summary>Sets both ends as one change. No arguments: any date.</summary>
    public void SetDates(DateTime? from = null, DateTime? to = null)
    {
        if (from == From && to == To)
        {
            ShowDates();
            return;
        }
        _setting = true;
        try
        {
            SetCurrentValue(FromProperty, from);
            SetCurrentValue(ToProperty, to);
        }
        finally
        {
            _setting = false;
        }
        OnDateChanged();
    }

    private void OnDateChanged()
    {
        if (_setting) return;
        ShowDates();
        DatesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetSpan(DateSpan span) => SetDates(Date(span.From), Date(span.To));

    private static DateTime Date(DateOnly day) => day.ToDateTime(TimeOnly.MinValue);

    /// <summary>What to mark in the tiles. With one end open, the year, month or day at the other end.</summary>
    private DateSpan? Shown
    {
        get
        {
            DateOnly? from = From is { } f ? DateOnly.FromDateTime(f) : null, to = To is { } t ? DateOnly.FromDateTime(t) : null;
            if (from is { } a && to is { } b) return new DateSpan(a, b);
            if (from is { } first)
                return DateSpan.Containing(first, first.Day != 1 ? SpanUnit.Day : first.Month != 1 ? SpanUnit.Month : SpanUnit.Year);
            if (to is { } last)
                return DateSpan.Containing(last, last.AddDays(1).Day != 1 ? SpanUnit.Day : last.Month != 12 ? SpanUnit.Month : SpanUnit.Year);
            return null;
        }
    }

    private void ShowDates()
    {
        Box.Text = Describe(From, To);
        _editing = false;
        var shown = Shown;
        Tiles.Span = shown is { } span && span.To.Year >= MinYear && span.From.Year <= MaxYear ? span : null;
        EarlierCheck.IsChecked = shown is not null && From is null;
        LaterCheck.IsChecked = shown is not null && To is null;
        EarlierCheck.IsEnabled = LaterCheck.IsEnabled = shown is not null;
        ClearButton.Visibility = shown is null ? Visibility.Hidden : Visibility.Visible;
        Hint.Text = Help;
    }

    private static string Describe(DateTime? from, DateTime? to) => (from is null && to is null
        ? "" : string.Create(CultureInfo.InvariantCulture, $"{from:yyyy-MM-dd} – {to:yyyy-MM-dd}")).Trim();

    // ---- Buttons and tiles -------------------------------------------------

    private void OnClear(object sender, RoutedEventArgs e) => SetDates();
    private void OnPrevious(object sender, RoutedEventArgs e) => Step(-1);
    private void OnNext(object sender, RoutedEventArgs e) => Step(1);
    private void OnOpen(object sender, RoutedEventArgs e) => Open(toTiles: true);

    /// <summary>Moves by the range's own length. An open end stays open.</summary>
    private void Step(int count)
    {
        if (_editing && !Commit()) return;
        if (Shown is not { } shown) SetSpan(DateSpan.Year(MaxYear));
        else if (shown.Step(count) is { } next && (count < 0 ? next.To.Year >= MinYear : next.From.Year <= MaxYear))
            SetDates(From is null ? null : Date(next.From), To is null ? null : Date(next.To));
    }

    private void OnPicked(object? sender, EventArgs e)
    {
        if (Tiles.Span is { } span) SetSpan(span);
    }

    private void OnEarlier(object sender, RoutedEventArgs e)
    {
        if (Shown is { } s) SetDates(EarlierCheck.IsChecked == true ? null : Date(s.From), Date(s.To));
    }

    private void OnLater(object sender, RoutedEventArgs e)
    {
        if (Shown is { } s) SetDates(Date(s.From), LaterCheck.IsChecked == true ? null : Date(s.To));
    }

    /// <summary>A double-click picks and closes.</summary>
    private void OnTilesReleased(object sender, MouseButtonEventArgs e)
    {
        if (_closeOnRelease) DropDown.IsOpen = false;
        _closeOnRelease = false;
    }

    private void Open(bool toTiles)
    {
        // The theme can change while the app runs, so the colors are read each time.
        Panel.Background = new SolidColorBrush(Tiles.BackColor);
        Panel.BorderBrush = new SolidColorBrush(Tiles.LineColor);
        TextElement.SetForeground(Panel, new SolidColorBrush(Tiles.TextColor));
        DropDown.IsOpen = true;
        if (toTiles) Tiles.Focus();
        else Box.Focus();
    }

    // The click that closes the tiles must not open them again.
    private void OnOpened(object? sender, EventArgs e)
    {
        OpenButton.IsHitTestVisible = false;
        WatchEscape(true);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        OpenButton.IsHitTestVisible = true;
        if (Keyboard.FocusedElement is null || Panel.IsKeyboardFocusWithin) Box.Focus();
        WatchEscape(IsKeyboardFocusWithin);
    }

    // ---- Typing ------------------------------------------------------------

    private void MakeRoomForButtons()
    {
        var padding = Box.Padding; // from the theme
        double left = Math.Max(4, padding.Left);
        Box.Padding = new Thickness(left, padding.Top, Buttons.ActualWidth + 4, padding.Bottom);
        Placeholder.Margin = new Thickness(left + 3, 0, 0, 0);
    }

    private void OnBoxEntered(object sender, KeyboardFocusChangedEventArgs e)
    {
        // The Fluent theme shows its own clear button in a focused TextBox, right under the buttons here.
        if (Box.Template?.FindName("DeleteButton", Box) is UIElement clear) clear.Visibility = Visibility.Collapsed;
        Box.SelectAll();
    }

    private void OnBoxPressed(object sender, MouseButtonEventArgs e)
    {
        // The first click selects everything, so that typing replaces it, and opens the tiles.
        // It opens them on release, because a popup that opens on the press closes on the release.
        if (Box.IsKeyboardFocusWithin) return;
        Box.Focus();
        _openOnRelease = true;
        e.Handled = true;
    }

    private void OnBoxReleased(object sender, MouseButtonEventArgs e)
    {
        if (_openOnRelease) Open(toTiles: false);
        _openOnRelease = false;
    }

    private void OnBoxLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        // A click on a tile replaces what was being typed.
        if (_editing && (Tiles.IsKeyboardFocusWithin || !Commit())) ShowDates();
    }

    private void OnTyped(object sender, TextChangedEventArgs e)
    {
        _editing = true;
        Placeholder.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Hint.Text = !TryRead(out var from, out var to) ? Examples
            : from is null && to is null ? "Enter: any date" : $"Enter: {Describe(from, to)}";
    }

    /// <summary>A digit typed on the tiles starts a new entry in the box.</summary>
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (!Tiles.IsKeyboardFocused || e.Text.Length != 1 || !char.IsAsciiDigit(e.Text[0])) return;
        e.Handled = true;
        Box.Focus();
        Box.Text = e.Text;
        Box.CaretIndex = 1;
    }

    private bool TryRead(out DateTime? from, out DateTime? to)
    {
        from = to = null;
        string text = Box.Text.Trim();
        if (text.Length == 0) return true;

        bool openStart = false, openEnd = false;
        if (OpenEnd.Match(text) is { Success: true } end) (text, openEnd) = (end.Groups[1].Value, true);
        else if (OpenStart.Match(text) is { Success: true } start) (text, openStart) = (start.Groups[1].Value, true);

        if (!DateSpan.TryParse(text, MaxYear, out var span)) return false;
        if (!openStart) from = Date(span.From);
        if (!openEnd) to = Date(span.To);
        return true;
    }

    private bool Commit()
    {
        if (!TryRead(out var from, out var to)) return false;
        SetDates(from, to);
        return true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        bool alt = Keyboard.Modifiers == ModifierKeys.Alt;
        switch (e.Key == Key.System ? e.SystemKey : e.Key)
        {
            case Key.Enter:
                // Takes over the typed dates and lets the key go on, to a search or a default button.
                if (_editing && !Commit())
                {
                    e.Handled = true;
                    Open(toTiles: false);
                    Hint.Text = Examples;
                }
                else if (Panel.IsKeyboardFocusWithin)
                {
                    // The key would be lost with the tiles, so it is sent again from the box.
                    e.Handled = true;
                    DropDown.IsOpen = false;
                    Dispatcher.BeginInvoke(ResendEnter, DispatcherPriority.Input);
                }
                else DropDown.IsOpen = false;
                break;
            case Key.LeftAlt or Key.RightAlt when _editing:
                // An access key such as Alt+S presses its button without taking the focus from here.
                Commit();
                break;
            case Key.F4 when !alt:
                e.Handled = true;
                if (DropDown.IsOpen) DropDown.IsOpen = false;
                else OpenFromKeyboard();
                break;
            case Key.Down when Box.IsKeyboardFocused:
                e.Handled = true;
                OpenFromKeyboard();
                break;
        }
    }

    private void ResendEnter()
    {
        if (Box.IsKeyboardFocused && PresentationSource.FromVisual(Box) is { } source)
            InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    }

    private void OpenFromKeyboard()
    {
        bool read = !_editing || Commit();
        Open(toTiles: read);
        if (!read) Hint.Text = Examples;
    }

    // Esc closes the tiles or undoes the typing. It is caught before the window sees it, since many
    // windows close on Esc in PreviewKeyDown, which reaches them before it reaches this control.
    private void WatchEscape(bool on)
    {
        InputManager.Current.PreProcessInput -= OnInput;
        if (on) InputManager.Current.PreProcessInput += OnInput;
    }

    private void OnInput(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is not KeyEventArgs { Key: Key.Escape } key || key.RoutedEvent != Keyboard.PreviewKeyDownEvent) return;
        if (!DropDown.IsOpen && !_editing) return;
        e.Cancel();
        ShowDates();
        DropDown.IsOpen = false;
        Box.SelectAll();
    }
}
