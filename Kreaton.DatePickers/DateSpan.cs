using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Kreaton.DatePickers;

public enum SpanUnit { Day, Month, Year }

/// <summary>A range of whole days. Both ends are included.</summary>
public readonly record struct DateSpan
{
    public DateOnly From { get; }
    public DateOnly To { get; }

    public DateSpan(DateOnly a, DateOnly b) => (From, To) = a <= b ? (a, b) : (b, a);

    public static DateSpan Year(int year) => new(new(year, 1, 1), new(year, 12, 31));

    public static DateSpan Month(int year, int month) =>
        new(new(year, month, 1), new(year, month, DateTime.DaysInMonth(year, month)));

    public static DateSpan Day(DateOnly day) => new(day, day);

    /// <summary>The whole day, month or year that contains the date.</summary>
    public static DateSpan Containing(DateOnly date, SpanUnit unit) => unit switch
    {
        SpanUnit.Year => Year(date.Year),
        SpanUnit.Month => Month(date.Year, date.Month),
        _ => Day(date),
    };

    /// <summary>The largest unit that this span consists of a whole number of.</summary>
    public SpanUnit Unit =>
        From.Day != 1 || To.Day != DateTime.DaysInMonth(To.Year, To.Month) ? SpanUnit.Day
        : From.Month == 1 && To.Month == 12 ? SpanUnit.Year
        : SpanUnit.Month;

    public int Days => To.DayNumber - From.DayNumber + 1;

    public bool Contains(DateOnly date) => date >= From && date <= To;
    public bool Contains(DateSpan other) => other.From >= From && other.To <= To;
    public bool Overlaps(DateSpan other) => other.From <= To && other.To >= From;

    /// <summary>The smallest span that covers both.</summary>
    public DateSpan Union(DateSpan other) =>
        new(From < other.From ? From : other.From, To > other.To ? To : other.To);

    /// <summary>
    /// Moves by the span's own length: 2001 to 2002, March to April, Q1 to Q2.
    /// Returns null if that would leave the calendar.
    /// </summary>
    public DateSpan? Step(int count)
    {
        int months = (To.Year - From.Year) * 12 + To.Month - From.Month + 1;
        return Unit == SpanUnit.Day ? Move(0, Days * count) : Move(months * count, 0);
    }

    /// <summary>Moves by the next larger unit: a day by a month, a month by a year, a year by a decade.</summary>
    public DateSpan? StepLarge(int count) =>
        Move(count * (Unit switch { SpanUnit.Day => 1, SpanUnit.Month => 12, _ => 120 }), 0);

    private DateSpan? Move(int months, int days)
    {
        try
        {
            var from = From.AddMonths(months).AddDays(days);
            var to = To.AddMonths(months).AddDays(days);
            // Whole months stay whole: 28 February moves to 31 March.
            return Unit == SpanUnit.Day
                ? new DateSpan(from, to)
                : new DateSpan(from, Month(to.Year, to.Month).To);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{From:yyyy-MM-dd} – {To:yyyy-MM-dd}");

    // ---- Typed input -------------------------------------------------------

    private static readonly Regex Separator =
        new(@"\s*(?:\.{2,}|–|—)\s*|\s+(?:-|to|til)\s+", RegexOptions.IgnoreCase);

    private static readonly string[] MonthFormats = ["yyyy-M", "yyyy/M", "yyyy.M", "yyyyMM", "M/yyyy", "M-yyyy", "M.yyyy"];

    private static readonly string[] DayFormats =
        ["yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "yyyyMMdd", "d/M/yyyy", "d-M-yyyy", "d.M.yyyy"];

    /// <summary>
    /// Reads "2001", "01", "2001-03", "2001-03-15", "15/3/2001", or two of those as a range:
    /// "2001-2005", "01-05", "2001-03..2002-06". Two-digit years are the latest match up to maxYear.
    /// </summary>
    public static bool TryParse(string text, int maxYear, out DateSpan span)
    {
        span = default;
        text = text.Trim();

        var parts = Regex.IsMatch(text, @"^(\d{4}-\d{4}|\d{2}-\d{2})$")
            ? text.Split('-')
            : Separator.Split(text);

        if (parts.Length > 2 || !TryParsePeriod(parts[0], maxYear, out var first)) return false;
        if (parts.Length == 1)
        {
            span = first.Value;
            return true;
        }
        if (!TryParsePeriod(parts[1], maxYear, out var second)) return false;
        span = first.Value.Union(second.Value);
        return true;
    }

    private static bool TryParsePeriod(string text, int maxYear, [NotNullWhen(true)] out DateSpan? span)
    {
        span = null;
        var culture = CultureInfo.InvariantCulture;

        if (Regex.IsMatch(text, @"^(\d{2}|\d{4})$"))
        {
            int year = int.Parse(text, culture);
            if (text.Length == 2) year = maxYear - (maxYear - year) % 100;
            if (year is >= 1 and <= 9999) span = Year(year);
        }
        else if (DateOnly.TryParseExact(text, DayFormats, culture, DateTimeStyles.None, out var day))
            span = Day(day);
        else if (DateOnly.TryParseExact(text, MonthFormats, culture, DateTimeStyles.None, out var month))
            span = Month(month.Year, month.Month);

        return span is not null;
    }
}
