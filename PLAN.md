# GridQuill — Project Plan

## Scope

GridQuill is a **Windows desktop utility** that provides a spreadsheet-style editing surface for **GitHub-Flavored Markdown (GFM) pipe-tables**. Core value is 100% offline and AI-free:

- Parse a Markdown table into an editable grid and serialize it back as clean, column-aligned GFM.
- Full grid editing: cell edit, row/column insert/delete/reorder, per-column alignment.
- CSV/TSV import/export and clipboard paste-as-table / copy-as-Markdown.
- Handle files containing multiple tables and surrounding prose without corrupting non-table content.

Optional, strictly opt-in **local-AI** features layer on top (generate/clean/suggest) via a locally hosted small model. AI is never required for any core feature.

## Architecture / tech approach

- **Language / runtime:** C# on **.NET 8**.
- **UI framework:** **WPF** (mature, native Win10/11 look, strong data-grid ecosystem). The editable grid is built on `DataGrid` (or a virtualized custom grid for large tables).
- **Markdown table engine:** a dedicated parser/serializer module (informed by the Markdig AST for locating tables within a document, but with GridQuill's own model for round-trip fidelity and alignment control).
- **Document model:**
  - `MarkdownDocument` — ordered list of blocks (prose spans + `TableBlock`s) so non-table text is preserved verbatim on save.
  - `TableModel` — headers, rows, per-column `Alignment` (Left/Center/Right/None).
- **Serialization:** deterministic aligned-pipe writer; column widths computed from widest cell; alignment markers (`:--`, `:-:`, `--:`) emitted per column.
- **Import/Export:** CSV/TSV via a small delimited-text reader; clipboard sniffing to auto-detect TSV (Excel) vs Markdown vs CSV on paste.
- **Local-AI adapter:** thin HTTP client targeting an OpenAI-compatible `/v1/chat/completions` endpoint (Ollama / llama.cpp). Endpoint + model configurable; feature-detected at startup and hidden when absent. All calls to `localhost` only.
- **Settings:** JSON file next to the executable (portable) or `%APPDATA%\GridQuill` (installed).
- **Testing:** xUnit for the parser/serializer round-trip and CSV/clipboard logic (the highest-risk, most testable core).

## Milestones

- **M1 — Core round-trip:** Load a `.md`, find the first GFM table, render it in an editable grid, edit cells, save back with correct alignment. Round-trip unit tests.
- **M2 — Structural editing:** Insert/delete/reorder rows and columns; rename headers; set per-column alignment via header context menu; undo/redo.
- **M3 — Interop:** CSV/TSV import & export; paste-as-table (auto-detect delimiter) and copy-as-Markdown to clipboard.
- **M4 — Documents at scale:** Preserve surrounding prose; support multiple tables per file with a table picker; sort-view and find/replace within the grid; virtualization for large tables.
- **M5 — Local-AI assist:** Configurable local endpoint; Generate/Clean-up/Suggest-headers actions; graceful hide when no model present.
- **M6 — Packaging:** MSIX or Inno Setup installer + portable zip; app icon; signed release via GitHub Actions; auto-update check (offline-friendly).

## Non-goals

- Not a full spreadsheet: no formulas, charts, pivot tables, or cell styling beyond column alignment.
- Not a general Markdown editor (that's a sibling tool) — GridQuill focuses on the *table* editing experience.
- No cloud sync, accounts, or telemetry.
- No mandatory AI; no remote/hosted model calls — local endpoints only.
- Cross-platform (macOS/Linux) is out of scope for now; Windows-first.

## Packaging target for Windows

- **Primary:** self-contained .NET 8 build packaged as an **MSIX** installer (or Inno Setup `.exe` fallback) for Win10 1809+ / Win11 x64.
- **Portable:** self-contained single-folder zip that runs without admin rights; settings stored next to the executable.
- **CI:** GitHub Actions builds both artifacts and attaches them to tagged releases; code-signing when a cert is available.
