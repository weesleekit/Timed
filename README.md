# Timed

Tracks working time against a contracted number of hours a week, for people whose days don't run neatly from nine to five.

Press **Start** when you begin and **Stop** when you finish. The main window shows how far through the week's hours you are, whether you're ahead of your usual working pattern, and how much extra you need to find. What you worked on can be filled in at any point: before, during or days later.

## How it works

- **Blocks.** You record blocks of time. Each can have any number of projects, or none yet. When several projects share a block, its time is shared equally between them, so project totals add up to the hours you worked.
- **Working days start at 5am** local time, so late nights belong to the day before. Times are stored in UTC along with the time zone they were recorded in, so days stay put when you travel.
- **Working pattern.** Settings holds your normal week, including unpaid breaks. It's shaded on the timeline and used to work out whether you're on track.
- **Breaks.** A project that doesn't count towards hours gets its own button. Lunch and Break are there to start with.
- **Days off.** Right-click a day on the timeline to mark it as leave. That takes 8 hours off the week's target.
- **Time away.** If you leave the PC while recording, it asks what you were doing when you get back.
- **Forgotten Start.** If you're at the PC in your pattern hours and not recording, it asks whether you've started and offers the time you sat down. It needs to be open to do that, so it starts with Windows and closing the window leaves it in the notification area. Right-click it there to exit. Both can be turned off in Settings.
- **Timeline.** Click a block to change it, drag across an empty space to add one, and hold Ctrl to pick several and tag them together.

## Azure DevOps

Timed can list your open work items so you can tag them like any other project. In Settings, enter your organisation and a personal access token with only the **Work Items (Read)** scope. It never changes anything in Azure DevOps.

## Your data

Everything is in a SQLite database, `%APPDATA%\Timed\Timed.db`. It runs in memory while the app is open and is written to disk in the background about a second after each change. The previous save is kept next to it as `Timed.db.bak`. Start the app with `--data <folder>` to use a different folder.

Choose a backup folder in Settings to keep a dated copy for each of the last 30 days, refreshed every hour and on exit. To restore one, exit Timed and copy it over `Timed.db`.

To bring in history from version 1, use **Import old data** in Settings and choose the old `UserData.txt`. Old tasks become notes.

## Building

Needs the .NET 11 SDK.

| Project | What's in it |
|---|---|
| `Timed` | The Windows Forms app |
| `Timed.Core` | The database, the hours calculations, importing and Azure DevOps |
| `Timed.Tests` | Tests for `Timed.Core` |

Run the tests with `dotnet test --solution Timed.sln`. After changing the database classes, add a migration with `dotnet tool restore` and then `dotnet dotnet-ef migrations add <Name> --project Timed.Core -o Data/Migrations`. The app applies migrations when it starts.

The contracted hours and working pattern a new database starts with are in `Timed.Core/Data/Defaults.cs`.
