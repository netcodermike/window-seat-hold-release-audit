# Window Seat Hold Release Audit

Replay a synthetic reservation log and flag confirmations after a seat hold expired.

![Excerpt of the sample command output](docs/demo.webp)

## Run

Install the .NET 8 SDK and run these commands from the repository root.

```sh
dotnet build --nologo -c Release
dotnet bin/Release/net8.0/App.dll sample.json
```

## Input and rules

Supply an `events` array with one record for each synthetic `hold`, `confirm`, or `release` action. Each record has an `at` timestamp, a `seat`, and a `holdId`. A new hold adds an `expiresAt` timestamp. Timestamps include seconds and a numeric UTC offset or `Z`. Records arrive in chronological order. Array order breaks ties and event numbers count from one.

A hold expires at the exact cutoff. A confirmation before the cutoff keeps the seat occupied for the rest of the log. A release before the cutoff frees the seat. Expired holds remain in the audit history so a late confirmation can be flagged even after the seat has been offered again. The JSON report gives totals and records late confirmations, attempts against unknown holds, and actions blocked by the current state.

The sample uses invented seats and hold identifiers.


## Verify

After building, run `python check.py` with Python 3.11 or newer.
The checks cover the sample, edge cases, and invalid inputs.
