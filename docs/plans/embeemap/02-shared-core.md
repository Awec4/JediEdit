# MAP-02 Extract the shared .NET core

[Overview and dependencies](README.md#phase-sequence) · [Previous](01-linked-workflow.md) · [Next](03-map-editor.md)

MAP-09 owns independent extraction and the headless smoke test. Only
MAP-02.03 needs MAP-01.01 and MAP-01.02. The host trial can run in parallel.

- [ ] **MAP-02.01** Create a core library in `JediEdit.sln`. Exclude its sources from the
  root app's recursive compile glob and reference the library from app and tests.
  Move FA tokens, parser, game files and profile resolution first, preserving
  public behavior. Keep Avalonia, ReactiveUI and file pickers in the host.
- [ ] **MAP-02.02** Move template lookup, validation and save planning behind testable
  services. Inject template roots and file access. Register code pages before
  decoding Windows-1252 in every executable entry point.
- [ ] **MAP-02.03** Add a project session keyed by source identity and virtual path. Track
  current revision, saved revision, pending edits and external file changes.
  Route both single-file mode and project tabs through the same commit rules.
- [ ] **MAP-02.04** Specify project overlays ahead of installed assets. Retain existing
  duplicate ordering within each tier, including loose-file AddOrder. Expose
  winner, shadowed sources and reason to callers.
- [ ] **MAP-02.05** Add a console smoke test that exercises the parser, validation
  and read-only lookup with no Avalonia initialization. Split core extraction
  from the map session: parser, validation and read-only lookup can be tested
  without the MAP-01.02 manifest; only the project session in MAP-02.03 depends
  on the linked fixture.

**Exit check.** Run existing xUnit tests plus fixtures for BOM, mixed line
endings, unknown tokens, spaced flags, omitted levels, reverted edits and
duplicate winners. Open and close a loose file without loading map dependencies.
