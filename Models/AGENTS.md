# Models

- Extend FaToken, FaParser and FaDocument together. Preserve raw segments and unknown
  constructs. Use document block and value operations for structural changes.
- GameFile owns original bytes, encoding/BOM, lazy document and pending edits.
  GameProfile owns files, AssetIndex and MapLinks and builds deduplicated GameEntry rows.
- Exercise untouched byte equality and targeted edits with non-canonical inputs.
