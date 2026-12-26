# Compact project commands

Use PowerShell 7 or Windows PowerShell 5.1 with the .NET 10 SDK.
The examples run from the repository root.
Each script resolves paths relative to itself. The normal dotnet commands still work.

```powershell
./tools/build.ps1
./tools/test.ps1 SaveServiceTests
./tools/test.ps1 -Fast
./tools/test.ps1 -Full
./tools/inspect-template.ps1 mbch -Field health
./tools/inspect-enum.ps1 animations -Search BOTH_RUN -Limit 3
./tools/check-tools.ps1
```

## Builds and tests

The default test run and `-Fast` exclude Category=Corpus. A positional name filters
by fully qualified name substring across the suite. Use `-Full` for the entire suite.
A missing corpus causes the optional scans to skip.

Build summaries show up to five distinct errors, or five distinct warnings when
there are no errors. The scripts preserve dotnet failure codes. Empty selections,
missing or malformed reports and reported test failures all return a nonzero exit
code, even when dotnet exits successfully. The runner clears the previous report
for the selected filter before starting. Host errors appear alongside any failed
assertions already recorded. Test output
shows the total, failures, skipped results and elapsed time including the build.
For failures it includes up to three examples with short messages and stack traces.
Full console logs and test reports are under ignored `obj/agent/`. Each run replaces
the previous output for that command and filter.

All build, test and inspection helpers in one checkout share an exclusive file lock
under `obj/agent/`. Concurrent calls wait up to ten minutes, including calls with
different filters. The lock covers the build and use of its outputs. The OS releases
it on process exit. Leave the lock file in place. Direct dotnet and IDE builds do
not use this lock, so run them separately.

Run `./tools/check-tools.ps1` to check the build, composed data, output
limits, empty searches, targeted tests and an unmatched filter. It also runs
`check-regressions.ps1` for diagnostic prioritization, concurrent helpers, paths
containing brackets, stale and incomplete reports, inconsistent exit codes,
skipped tests, an assertion failure and an early host exit. Intentional failures run in a separate
xUnit project under `obj/agent/probe/`. The probes use the current PowerShell session.
PowerShell 7 also checks the assertion failure in Windows PowerShell 5.1 when available.

## Looking up data

The small console project in Inspector references JediEdit. The inspection scripts
build it on demand and query the working tree with TemplateService and EnumDataService.
They use the combined enum data across games. Output is a summary of loaded data.
Use the template tests to validate schema changes.

- Give a format name, extension or scoped filename such as `weapons.dat`.
  Field lookup prefers exact keys and dotted paths, then checks dynamic keys
  and case-insensitive substrings in paths or labels. Omit `-Field` to browse.
- Give an enum ID. `-Search` matches a literal substring of the value or label
  without regard to case. Omit it to browse.
- Both commands print up to 20 matches by default. Set `-Limit` from 1 to 100.
  Lines are capped at 240 characters. Unknown names and empty results return 1.

## Giving agents a focused task

Include a reproducible symptom, relevant file or type if known, an invariant and
a way to verify the result. For example, adapt this prompt to the issue at hand.

> Switching entries reorders untouched flags. Start with FlagsFieldViewModel and
> FieldViewModel. Preserve authored casing, spacing and order. Add a regression
> test with non-canonical input. Run focused tests and then the full suite.
> Summarize the changed behavior and test results briefly.

Keep related fixes in one session and start fresh for unrelated work. Separate
broad audits from implementation. Where supported, use lower reasoning effort for
routine edits and reserve parallel agents for independent work that justifies
duplicating context. Review usage across comparable tasks to measure savings.
