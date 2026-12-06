# Implementation

## Overview

This Rodrigo Toledo's solution to Axpo's coding challenge.
This is a .NET 10 worker application that periodically retrieves power trades for a report date, aggregates their period volumes, and writes a CSV power-position report. The reporting cadence, retry policy, and output locations are all configurable via th.

## How to execute the application
For a "quick" run, simply compile the application and run it as a Windows console app.
Make sure you modify the appsettings.json file to match your cadence, retry policy, and file paths (see the Configuration section for further details).
As per the specs, the application will fetch the current's day trades, aggregate them into a single entry per time period, and create a machine readable CSV file in the configured path (in the ReportFilePath setting). It is worth mentioning that the date the trades are fetched at as well as the date and time in the CSV file name are in London time, regardless of the location and timezone of the machine executing the application. This means that if the application is executed at 7PM EST, the trade dates will be D + 1.
As mentioned above, the application can also be installed as a Windows service - possibly even installed and executed within a Docker container - although neither of these options has been verified, so no instructions can be provided as this was not specified in the requirements.

## Projects and responsibilities

- **Axpo.PowerIntraDayReport.Console** contains the host entry point. It loads embedded `appsettings.json` defaults and optionally overlays an external `appsettings.json` beside the application, configures Windows Service hosting, registers the worker, and runs the host.
- **Axpo.PowerIntraDayReport.Worker** contains `Scheduler` - a `BackgroundService` that triggers report generation immediately and then on a `PeriodicTimer`.
- **Axpo.PowerIntraDayReport.Services** contains `ReportGeneratorService`, which coordinates trade retrieval, aggregation, and report writing.
- **Axpo.PowerIntraDayReport.Providers** adapts the supplied `PowerService.dll` API to the application's trade-provider interface.
- **Axpo.PowerIntraDayReport.Core** contains the application's common code, which currently includes shared models and London-time conversion helper to keep code DRY.
- **Axpo.PowerIntraDayReport.Writers** formats aggregated periods as CSV and writes the result to a file through a file-system abstraction.
- **Axpo.PowerIntraDayReport.Tests** contains all NUnit tests (which currently cover aggregation, scheduling, CSV formatting, and file operations).

## Runtime flow and dependency injection

1. `Program` creates the generic host, loads configuration, enables Windows Service integration, and calls `AddWorker`.
2. `AddWorker` registers `Scheduler` as a hosted service and calls `AddServices`, registers the report service, provider and writer components, and `TimeProvider.System`.
3. The scheduler calls `IReportGeneratorService.GenerateReportAsync` with the current Europe/London time.
4. `ReportGeneratorService` requests trades from `IPowerTradeProvider`, aggregates them with `TradesAggregatorHelper`, and calls `IReportWriter`.
5. `PowerTradeProvider` calls the supplied `IPowerService.GetTradesAsync` and maps its trade/period objects to the application's `PowerTrade` and `PowerPeriod` records.
6. `ReportWriter` formats rows through `IAggregatedPeriodCsvFormatter` and writes the file through `IReportFileSystem`.

The main application-facing interfaces are:

- `IReportGeneratorService`: generates a report for a supplied date and propagates cancellation.
- `IPowerTradeProvider`: retrieves application-model trades for a date.
- `IReportWriter`: writes ordered aggregated periods to configured final and temporary directories.
- `IAggregatedPeriodCsvFormatter`: converts aggregated periods to CSV rows.
- `IReportFileSystem`: abstracts directory creation, file writing, copying, and deletion.

The provider, report service, writer, and file-system interfaces isolate the orchestration from the supplied trading-system assembly and physical file operations.

These interfaces and abstractions give the system great granularity and isolation, allowing unit testing almost end to end with Moq mocks, from the task scheduler to the trades aggregate CSV writer. The only pieces that cannot be unit tested - for obvious reasons - are the PowerTradeProvider and the ReportFileSystem classes as those are edge abstractions.

To aid with services injection, each library provides it's own Services extensions that declares all libraries requires, sometimes invoking ANOTHER library's extensions.

## Scheduling, retries, and best-effort cancellation

`Scheduler` performs the first report immediately, then waits for `PeriodicTimer` ticks using the configured `ReportingInterval` (minutes). Each report run has a cancellation token source linked to the host shutdown token and configured with `CancelAfter(ReportingInterval)`. If a run exceeds that time and observes cancellation, the scheduler logs a warning and continues to the next timer tick rather than allowing the run's `OperationCanceledException` to fault the hosted service. Host shutdown cancellation is handled separately and ends the scheduler normally.

Ordinary report failures are logged and start a retry chain, controlled by `RetryIntervalSeconds` and `RetryCount`. A later successful scheduled run cancels an outstanding retry chain. Retry delays and report operations receive cancellation tokens so they can stop on run cancellation or host shutdown.

This is deliberately a **best-effort** response to the supplied provider API limitation. The external `IPowerService.GetTradesAsync(DateTime)` method has no cancellation-token parameter, so cancellation cannot interrupt a call that is blocked inside that API. The provider checks the token after the call returns; if cancellation was requested, it stops before mapping trades, aggregation, or writing. Because the scheduler awaits each report run, it does not start overlapping report generations, but an unresponsive provider can still delay subsequent scheduled work until it returns.

`PeriodicTimer` coalesces ticks that occur while the scheduler is busy. Consequently, this design does not guarantee that every scheduled occurrence produces an extract, nor does it provide a hard timeout for a non-cooperative provider.

Future work to enhance responsiveness could include enforcing a "timer" on GetTradesAsync that includes a timeout as well as respecting the cancellation token, thus allowing CancellationToken propagation as well ensure that the method doesn't consume all of a clocks' tick time.

## Trade aggregation and local time

`TradesAggregatorHelper` sums volumes by the trade period's 1-based period number, independent of array ordering. Trades in one aggregation must have the same delivery date. Missing period numbers up to the largest period are emitted with a zero volume; empty trade collections or collections with no periods produce no data rows.

Period 1 starts at 23:00 Europe/London on the calendar day before the delivery date. The helper converts this local start to UTC and advances one hour in UTC for each period, then maps each period back to London wall-clock time. This models daylight-saving transitions: spring-forward delivery days can have 23 periods, while fall-back days can have 25, including two chronological periods that both display as 01:00.

## CSV output

`ReportWriter` builds a filename using the current London time:

```text
PowerPosition_YYYYMMDD_HHMM.csv
```

The formatter emits the header `Local Time,Volume` followed by one row per aggregated period. The writer creates the temporary and destination directories, writes the CSV to the temporary path, copies it to the destination with overwrite enabled, then deletes the temporary file. The file-system abstraction propagates I/O failures; they are logged by the report service/scheduler and can trigger retries.

The process of writing to the temp folder and "moving" the final file to the final destination file ensures that the file is not opened by an application while it is being created, locking the file.
An alternative to this process can be to combine the entire output of the AggregatedPeriodCsvFormatter *Format* method into a single string and WRITE that, which could reduce the time the file is open.

The *Axpo.PowerIntraDayReport.Writers* class could easily be renamed to "Sinks" and implement an IReportWriter writer (or perhaps "IReportSink") that could write the same data to other types of media, such as a DB or write to an Azure Bus topic to allow other systems to consume these aggregates.

## Configuration

The shipped `appsettings.json` defines:

| Key | Purpose |
| --- | --- |
| `ReportingInterval` | Scheduled interval and per-run cancellation time limit, in minutes. |
| `RetryIntervalSeconds` | Delay between retries after a report failure. |
| `RetryCount` | Maximum retries for a failed scheduled report. |
| `ReportFilePath` | Destination directory for completed CSV reports. |
| `TempFilePath` | Directory used while creating a report before copying it to the destination. |
| `Logging` | Default and framework/application log levels. |

The scheduler validates that configured intervals are positive and that retry count is at least one. The report service validates that both configured paths are non-empty.
