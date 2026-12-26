# Tests

- Name tests by behavior and group with the feature. Partial classes share helpers and
  retain their original xUnit filter. See docs/testing.md for focused commands.
- Use Support/TempFolderTests for temporary folders and TestApp for settings isolation,
  templates and forms. Use SampleClasses, ModelFixtures or inline input. Never depend on
  named game files. Use lowercase tokens, spaced flags and omitted levels for round trips.
- Only [CorpusFact] in CorpusScanTests reads the ignored corpus. Skip when absent and
  remain independent of which files exist. Aggregate scans in one test with a count and
  first few failures instead of a theory case per file.
