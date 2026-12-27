# MAP-03 Host the map editor

[Overview and dependencies](README.md#phase-sequence) · [Previous](02-shared-core.md) · [Next](04-game-data-integration.md)

Requires a successful embedding trial and the phase 2 session API.

- [ ] **MAP-03.01** Pin a reviewed EmBeeMap revision and document how to update it.
  Separate React entry points from Tauri startup. Bundle production assets
  locally, retain notices and keep Node and Rust out of the text-only build.
- [ ] **MAP-03.02** Define shared JSON fixtures for a versioned handshake, request ID,
  project ID, document ID, base revision, operation, payload and typed errors.
  Start with open map, read asset, select entity, open document, apply edit,
  save snapshot and report diagnostics. Reject stale edits and unknown operations.
- [ ] **MAP-03.03** Restrict the bridge to the bundled origin and an allowlist of commands.
  Resolve asset IDs in the host. Use bounded binary reads and cancellation.
  Keep executable selection, filesystem writes and process launching in .NET.
- [ ] **MAP-03.04** Mount the viewport behind a feature flag. Forward theme tokens and
  focus changes. Keep camera motion and geometry gestures local. Send only
  committed changes and selection events. Checkpoint unsaved map state for
  explicit recovery without changing the saved project.
- [ ] **MAP-03.05** Test reconnects, timeouts, malformed messages, switching projects during
  a read and closing a dirty map. Offer linked mode if the runtime is unavailable.

**Exit check.** Load, edit, undo, save and reopen the fixture offline. Confirm
geometry, layers, selections and stamps survive and no late reply changes a
different project. Compare viewport performance with the phase 1 baseline.
