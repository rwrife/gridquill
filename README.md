# GridQuill

> A Windows desktop spreadsheet-style editor for **Markdown tables** — edit your data in a familiar grid, and GridQuill writes clean, auto-aligned GitHub-Flavored Markdown for you.

## Overview

GridQuill turns the tedious job of hand-editing Markdown tables into a point-and-click spreadsheet experience. Open (or paste) a Markdown table, edit cells in a real grid with Tab/Enter navigation, add/remove/reorder rows and columns, and GridQuill emits perfectly aligned GFM pipe-tables on save. Round-trips CSV/TSV in and out, and can optionally use a tiny local AI model to generate, clean up, or reshape tables — all offline.

GridQuill is **privacy-first**: every feature works fully offline. No account, no cloud, no telemetry. AI assistance is entirely optional and runs against a local model you control.

## Motivation

Markdown pipe-tables are great for humans to *read* but miserable to *edit* by hand:

- Column widths drift out of alignment the moment you change a value.
- Adding a column means editing every single row.
- Reordering rows/columns is manual copy-paste roulette.
- Pasting data from Excel/CSV means reformatting into pipes yourself.
- Wide tables become unreadable in a plain text editor.

GridQuill fixes all of that by giving you a spreadsheet view over the *same* Markdown your docs, READMEs, and wikis already use — no proprietary format, no lock-in.

## Use cases

- Maintaining comparison tables, pricing grids, or spec sheets in README/docs.
- Converting an Excel/CSV export into a clean Markdown table for a PR.
- Bulk-editing a large Markdown table (sort, filter-view, find/replace) without breaking alignment.
- Reshaping data: add/rename/reorder columns, set per-column alignment (left/center/right).
- Cleaning up a messy pasted table (inconsistent pipes, ragged rows) into valid GFM.
- (Optional AI) Generating a starter table from a natural-language prompt, or auto-filling/normalizing values, using a small local model.

## How to use (Windows-first quickstart)

**Requirements:** Windows 10 (1809+) or Windows 11, x64.

1. Download the latest `GridQuill-Setup.exe` (or the portable `.zip`) from the Releases page.
2. Run the installer (or unzip the portable build) and launch **GridQuill**.
3. `File → Open` a `.md` file, or paste a Markdown table directly with `Ctrl+V`.
4. If the file contains multiple tables, GridQuill shows a picker with previews so you can choose which one to edit.
5. Edit cells like a spreadsheet:
   - `Tab` / `Shift+Tab` — move between cells
   - `Enter` — next row
   - `Ctrl+Plus` / `Ctrl+Minus` — insert / delete row or column
   - Right-click a column header — set alignment, table sort-view, or rename
   - `Ctrl+H` — find/replace across all cells in the current table
6. `File → Save` (or `Ctrl+S`) replaces only the selected table block, preserving surrounding prose and other tables. Or `Ctrl+Shift+C` to copy the current table Markdown to your clipboard.

### Portable / no-install

GridQuill ships a portable build that runs from any folder with no admin rights — ideal for locked-down work machines. The portable release includes a `portable.mode` marker so app settings are stored in a local `data/` folder beside the executable.

## Example workflow

```text
1. Copy a range of cells from Excel  (Ctrl+C)
2. In GridQuill:  Edit → Paste as Table  (Ctrl+Shift+V)
      → GridQuill detects TSV and builds the grid
3. Right-click the "Price" column header → Align: Right
4. Drag the "Notes" column to the end to reorder
5. Ctrl+Shift+C  → clean Markdown table is now on your clipboard:

| Item     | Qty |   Price | Notes            |
| :------- | :-- | ------: | :--------------- |
| Widget   | 12  |  $4.50  | in stock         |
| Gadget   | 3   | $19.99  | backorder 2 wks  |
```

## Local-AI integration (optional)

GridQuill can talk to a **local** LLM runtime — no data ever leaves your machine:

- **Ollama** (`http://localhost:11434`) with a small model such as `qwen2.5:0.5b`, `llama3.2:1b`, or a MiniCPM-family model.
- Any **llama.cpp** / OpenAI-compatible server running on `localhost`.

AI-assisted actions (all opt-in, all local):

- **Generate table** — describe what you want ("3-column table of the planets with mass and moons") and GridQuill drops a starter grid in.
- **Clean up** — normalize inconsistent casing, units, or formatting across a column.
- **Suggest headers** — infer sensible column names from data you pasted without a header row.

If no local model is configured, all of these menu items are simply hidden and GridQuill works exactly the same in pure manual mode.

## Current status / milestones

🚧 **Early scaffolding.** Docs and backlog are being bootstrapped; implementation issues are tracked in the repo.

Roadmap (see `PLAN.md` for detail):

- **M1** — Parse & render a GFM table in an editable grid; save back aligned.
- **M2** — Row/column insert/delete/reorder + per-column alignment.
- **M3** — CSV/TSV import & clipboard paste-as-table; copy-as-Markdown.
- **M4** — Multi-table files, find/replace, sort view.
- **M5** — Optional local-AI assist (generate / clean / suggest headers).
- **M6** — Windows installer + portable packaging, signed release.

## License

MIT (see `LICENSE`).
