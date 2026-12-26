using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using Kreaton.DatePickers;
using Microsoft.Win32;

namespace DateSpanDemo;

public sealed record FileRow(string Name, DateTime Modified, long Size)
{
    public string SizeText => $"{Math.Max(1, Size / 1024):N0} KB";
}

public partial class MainWindow : Window
{
    private sealed class Score { public int Inputs; public bool Done; }

    private readonly Score _new = new(), _old = new();
    private List<FileRow> _files = [];
    private string _source = "";
    private DateSpan _goal;
    private bool _syncing;

    public MainWindow()
    {
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag); // date order in the standard boxes
        InitializeComponent();
        CountInputs(Pickers, _new);
        CountInputs(Standard, _old);
        LoadFiles(SampleFiles(), "sample files");
        SetGoal(DateSpan.Year(2001));
    }

    // The two tabs show the same range. The full panel can't show an open end, so it keeps its last range then.
    private void OnDatesChanged(object? sender, EventArgs e)
    {
        if (Dates.From is { } from && Dates.To is { } to)
        {
            _syncing = true;
            Picker.Span = new(DateOnly.FromDateTime(from), DateOnly.FromDateTime(to));
            _syncing = false;
        }
        FilterFiles();
        CheckScores();
    }

    private void OnSpanChanged(object? sender, EventArgs e)
    {
        if (!_syncing)
            Dates.SetDates(Picker.Span.From.ToDateTime(TimeOnly.MinValue), Picker.Span.To.ToDateTime(TimeOnly.MinValue));
    }

    private void OnTheme(object sender, RoutedEventArgs e) =>
        Application.Current.ThemeMode = Fluent.IsChecked == true ? ThemeMode.System : ThemeMode.None;

    // ---- File list ---------------------------------------------------------

    private void LoadFiles(List<FileRow> files, string source)
    {
        _files = files;
        _source = source;
        Dates.UsedDates = Picker.UsedDates = files.Select(f => DateOnly.FromDateTime(f.Modified)).ToList();
        FilterFiles();
    }

    private void FilterFiles()
    {
        // Compares whole days, so files from late on the last day are included.
        var shown = _files.Where(f => !(f.Modified.Date < Dates.From) && !(f.Modified.Date > Dates.To)).OrderBy(f => f.Modified).ToList();
        Files.ItemsSource = shown;
        Status.Text = $"{shown.Count:N0} of {_files.Count:N0} {_source}";
    }

    private async void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) != true) return;
        string path = dialog.FolderName;
        Status.Text = $"Reading {path}…";
        try
        {
            var files = await Task.Run(() => new DirectoryInfo(path)
                .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                .Select(f => new FileRow(Path.GetRelativePath(path, f.FullName), f.LastWriteTime, f.Length))
                .ToList());
            LoadFiles(files, $"files in {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Could not read {path}: {ex.Message}";
        }
    }

    private static List<FileRow> SampleFiles()
    {
        var random = new Random(1);
        (string Name, string Type)[] kinds =
            [("invoice", "pdf"), ("photo", "jpg"), ("report", "docx"), ("scan", "pdf"), ("contract", "pdf"), ("backup", "zip")];
        var start = new DateTime(DateTime.Today.Year - 29, 1, 1);
        int minutes = (int)(DateTime.Now - start).TotalMinutes;
        var files = new List<FileRow>();
        for (int i = 1; i <= 3000; i++)
        {
            var (name, type) = kinds[random.Next(kinds.Length)];
            var date = start.AddMinutes(random.Next(minutes));
            // Two empty years show how periods without files are dimmed.
            if (date.Year == start.Year + 2 || date.Year == start.Year + 13) continue;
            files.Add(new($"{name}-{i:0000}.{type}", date, random.Next(2_000, 9_000_000)));
        }
        return files;
    }

    // ---- Comparison with two standard date boxes ---------------------------

    /// <summary>Mostly whole years, sometimes a month, rarely single days.</summary>
    private static DateSpan RandomGoal()
    {
        int year = DateTime.Today.Year - Random.Shared.Next(1, 30), month = Random.Shared.Next(1, 13);
        int kind = Random.Shared.Next(10);
        if (kind < 7) return DateSpan.Year(year);
        if (kind < 9) return DateSpan.Month(year, month);
        int day = Random.Shared.Next(1, 20);
        return new(new(year, month, day), new(year, month, day + Random.Shared.Next(0, 9)));
    }

    private void OnNewTarget(object sender, RoutedEventArgs e) => SetGoal(RandomGoal());

    private void SetGoal(DateSpan goal)
    {
        _goal = goal;
        Target.Text = goal.ToString();
        // Both sides start from the current year.
        var start = DateSpan.Year(DateTime.Today.Year);
        Dates.SetDates(start.From.ToDateTime(TimeOnly.MinValue), start.To.ToDateTime(TimeOnly.MinValue));
        From.SelectedDate = From.DisplayDate = start.From.ToDateTime(TimeOnly.MinValue);
        To.SelectedDate = To.DisplayDate = start.To.ToDateTime(TimeOnly.MinValue);
        _new.Inputs = _old.Inputs = 0;
        _new.Done = _old.Done = false;
        ShowScores();
    }

    private void OnStandardChanged(object sender, SelectionChangedEventArgs e) => CheckScores();

    private void CheckScores()
    {
        _new.Done |= IsGoal(Dates.From, Dates.To);
        _old.Done |= IsGoal(From.SelectedDate, To.SelectedDate);
        ShowScores();
    }

    private bool IsGoal(DateTime? from, DateTime? to) =>
        from == _goal.From.ToDateTime(TimeOnly.MinValue) && to == _goal.To.ToDateTime(TimeOnly.MinValue);

    private void ShowScores()
    {
        static string Describe(Score s) =>
            $"{s.Inputs} {(s.Inputs == 1 ? "click or key" : "clicks and keys")}{(s.Done ? "  ✓" : "")}";
        NewScore.Text = Describe(_new);
        OldScore.Text = Describe(_old);
    }

    /// <summary>Counts clicks, key presses and wheel notches until the target is hit.</summary>
    private void CountInputs(UIElement element, Score score)
    {
        void Count()
        {
            if (score.Done) return;
            score.Inputs++;
            ShowScores();
        }

        element.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => Count()), true);
        element.AddHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler((_, _) => Count()), true);
        element.AddHandler(PreviewKeyDownEvent, new KeyEventHandler((_, e) => { if (!e.IsRepeat) Count(); }), true);
    }
}
