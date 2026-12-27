# MAP-07 Workspace and release

[Overview and dependencies](README.md#phase-sequence) · [Previous](06-build-and-play.md)

- [ ] **MAP-07.01** Finish the [workspace states](../../ui-design.md#planned-map-workspace),
  keyboard navigation, layout persistence and async close handling. Test all
  themes at minimum size and high DPI with long paths and multiple dirty tabs.
- [ ] **MAP-07.02** Run `dotnet build JediEdit.sln` and `dotnet test JediEdit.sln` with
  and without the optional corpus. Report skips and direct corpus dependencies.
  Run template and enum tests when templates or enums change.
- [ ] **MAP-07.03** Run EmBeeMap's type check, Vitest, production build, Edge smoke test
  and Tauri debug build. Add a Windows integration job for bridge fixtures,
  migration, package comparisons and a packaged-app offline launch.
- [ ] **MAP-07.04** Verify installation with and without the web runtime, compiler and game.
  Document prerequisites, migration, backup, recovery and linked-mode fallback
  in the user guide. Update architecture, testing, README and changelog.
- [ ] **MAP-07.05** Release behind an opt-in flag until the playable fixture passes in the
  installed app. Retain integrated source files if embedding is disabled.
  Never downgrade a project by overwriting its original v1 file.

**Exit check.** A fresh installation completes the playable milestone in one
window. A text-only user can still edit and save without map tooling installed.
Record remaining platform limitations before enabling integration by default.
