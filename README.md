# Kreaton.DatePickers

WPF controls that pick a date range in a click or two. Made for the usual case, a full year, and then a month
or single days when needed. Needs .NET 10 on Windows; no other dependencies.

- **DateSpanBox**: one line, in place of two `DatePicker`s and the "to" between them. The tiles drop down.
- **DateSpanPicker**: the same tiles as a panel that is always open.

`Demo` is an app for trying both: `dotnet run --project Demo`.

![The year, month and day tiles](https://raw.githubusercontent.com/kreaton/DatePickers/main/images/tiles.png)

## Adding it to an app

The package is on [GitHub Packages](https://github.com/kreaton/DatePickers/packages). GitHub wants a sign-in to
download from there, also for a public package.

**1. The app's repository** gets this `nuget.config` in its root, and then `dotnet add package Kreaton.DatePickers`:

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
    <add key="kreaton" value="https://nuget.pkg.github.com/kreaton/index.json" protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    <packageSource key="kreaton"><package pattern="Kreaton.*" /></packageSource>
  </packageSourceMapping>
</configuration>
```

**2. Each PC** signs in once, with the GitHub CLI in PowerShell. Use your own GitHub user name:

```powershell
gh auth refresh -h github.com -s read:packages
dotnet nuget add source https://nuget.pkg.github.com/kreaton/index.json --name kreaton --username USER --password (gh auth token)
```

**3. GitHub Actions** needs `packages: read` under `permissions`, and this for the steps that build:

```yaml
env:
  NuGetPackageSourceCredentials_kreaton: Username=${{ github.actor }};Password=${{ secrets.GITHUB_TOKEN }}
```

## Publishing a new version

Raise `Version` in `Kreaton.DatePickers.csproj` and push to `main`. The Publish workflow does the rest. A version
that is out already is not replaced.

## Selecting

| To get | Do |
|---|---|
| A full year | Click the year, or type `01` or `2001` and Enter |
| A full month | Click the year, then the month, or type `2001-03` and Enter |
| A day | Then click the day, or type `2001-03-15` and Enter |
| Several in a row | Drag across them, or type `2001-2005` |
| Any other start and end | Click the start, then Shift+click the end |
| Next or previous period | The ‹ › buttons, Left/Right or the mouse wheel |
| A larger jump | Up/Down (a year moves 10 years, a month 1 year, a day 1 month) |
| Extend the range | Shift+arrow |
| Year to month to day, and back | Page Down, Page Up |

Years run newest first, 30 of them, so among the years Right and Down lead to earlier ones. The › button is
always the later period.

Periods that contain none of the dates in `UsedDates` are dimmed.

## DateSpanBox

```xml
xmlns:dates="clr-namespace:Kreaton.DatePickers;assembly=Kreaton.DatePickers"

<dates:DateSpanBox x:Name="Dates" />
```

| Two DatePickers | DateSpanBox |
|---|---|
| `FromPicker.SelectedDate`, `ToPicker.SelectedDate` | `Dates.From`, `Dates.To` (`DateTime?`, both bindable) |
| Set or clear both | `Dates.SetDates(from, to)`, `Dates.SetDates()` |
| `SelectedDateChanged` on each | `DatesChanged`, once per change |

Null means no limit at that end, as with an empty `DatePicker`. To get that, type `2001-` or `-2005`, or pick
a period and tick "and later" or "and earlier". Any year can be typed, also one that is not in the list.

- A click in the box opens the tiles. So do F4 and Down. A double-click on a tile picks it and closes.
- Enter takes over what was typed and then goes on to the window, so it can also start a search.
- Esc closes the tiles or undoes the typing. Only the next Esc reaches the window.
- `MinYear`, `MaxYear` and `UsedDates` are optional.
- It follows the Fluent theme, light or dark, and the classic theme.

## DateSpanPicker

```xml
<dates:DateSpanPicker Span="{Binding Period}" MinYear="1996" UsedDates="{Binding FileDates}" />
```

`Span.From` and `Span.To` are `DateOnly`, and both days are included. If you compare against a
`DateTime`, use `date < To.AddDays(1)` so that files from the last day are not missed.
`MinYear`, `MaxYear` and `UsedDates` are optional.
