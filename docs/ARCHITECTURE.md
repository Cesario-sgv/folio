# Architecture

This document is a quick tour of how Folio is put together. It is aimed at contributors who want to fix a bug or
add a feature without reading every file first.

## Bird's-eye view

Folio is a single Windows Forms executable targeting `net8.0-windows`. There are no NuGet dependencies: everything
runs on the .NET 8 base class libraries (`System.Drawing`, `System.Windows.Forms`, `System.Text.Json`,
`System.IO.Compression`).

```text
┌──────────────────────────────────────────────────────────────────────┐
│ src/Views, src/UI          Presentation layer                        │
│   MainForm partials · Sheets · Theme · custom-painted controls       │
├──────────────────────────────────────────────────────────────────────┤
│ src/Core                   Engine and services                       │
│   BrushEngine · Runtime · PageRenderer · Recognizer · ColorMath      │
│   Storage · Export · JournalTransfer · SelfTest · Welcome · Sound    │
└──────────────────────────────────────────────────────────────────────┘
```

`Program.Main` is the only entry point. Passing `--selftest` runs `SelfTest.Run` instead of opening the normal
window; anything unexpected is logged to `%APPDATA%\Folio\folio-error.log`.

## The page model

A **journal** owns pages; each page has a template, a background colour and a list of vector/text objects
(`Models.cs`). Ink is *not* stored in the JSON model: it lives in a raster layer managed by `PageRuntime`.

Page dimensions are fixed at **1024 × 768** logical units. `PageRuntime` keeps three layers:

| Layer | Purpose |
|---|---|
| `Art` | Committed ink (transparent bitmap). |
| `Composite` | Cached composition of background + template + art + objects, split into 256 px tiles (4 × 3). Only dirty tiles are recomposed. |
| `Overlay` | The in-progress stroke preview, drawn on top without touching `Art`. |

Undo/redo is an operation log capped at 250 entries:

- `RasterOp` stores compressed before/after patches of the affected rectangle.
- `ObjectsOp` stores before/after JSON snapshots of the page objects.
- History is serialised into `ink.bin` next to the raster data, so undo survives restarts.

## Ink pipeline (`BrushEngine.cs`)

1. Raw pointer samples are smoothed with a **One Euro filter** (`Geometry.OneEuroFilter`) to remove jitter without
   adding lag.
2. Velocity drives stamp width, tapering at stroke ends. The pen gets thicker when moving fast; the marker keeps a
   constant width.
3. Each tool has its own stamping strategy:
   - **Pencil** samples a grain texture anchored to page coordinates so redrawing over an area keeps the same grain.
   - **Watercolour** paints through a per-stroke mask so a single stroke does not darken where it crosses itself, and
     pigments are mixed in pigment space (see below) rather than alpha-blended.
   - **Eraser** restores transparency; **Smudge** samples and pushes ink along the drag direction.
   - **Fill** flood-fills inside a closed shape or a dragged area; **Spotlight** dims everything outside the dragged
     region.
4. When a stroke ends the engine commits a patch into `Art` and pushes a `RasterOp`, so the change can be undone,
   redone and persisted.

Colour lives in `ColorMath.cs`: sRGB helpers, a Kubelka–Munk-inspired pigment mix (yellow + blue yields green),
OKLab distance for palette matching and HSB conversions.

## Shape recognition (`Recognizer.cs`)

The diagram tool runs `Recognizer.Recognize` on the raw stroke. The stroke is resampled to 64 points, tested for
closure, simplified to find corners and then scored against templates: line, arc, circle, ellipse, triangle,
rectangle, diamond, polygon, star and arrow. If no candidate scores well enough the stroke is kept as free ink.

## Rendering (`PageRenderer.cs`)

`PageRenderer` paints everything that is not raw ink: paper grain, built-in and custom templates, vector shapes,
text objects with styles (Title, Body, Bullet, Checkbox), clips, covers and thumbnails. The canvas reuses these
primitives when exporting so that what you see on screen matches the exported file.

## Persistence (`Storage.cs`)

```text
%APPDATA%\Folio
├── Library.json                      # journals index, clips, settings
├── Journals\<journal-id>\
│   ├── journal.json
│   ├── cover.jpg                     # optional photo cover
│   └── Pages\<page-id>\
│       ├── page.json                 # template, background, objects
│       ├── ink.bin                   # raster layer + undo/redo history
│       ├── thumb.jpg
│       └── tiles\tile_<row>_<col>.bin
├── Clips\                            # reusable clippings (images + metadata)
├── CustomTemplates\                  # custom templates as PNG
└── RecentlyDeleted\<journal-id>\     # journals deleted within the last 30 days
```

All writes go through `Storage.AtomicWrite`: data is written to a temporary file and then moved into place, which
keeps the library consistent if the process is terminated mid-save. The autosave loop in `MainForm` flushes dirty
pages shortly after edits (≈ 0.5 s in the self-test).

`JournalTransfer` packs one journal into a single `.folio` file (a zip containing `journal.json`, the cover, every
page folder and any custom templates it references) and imports it back on another machine.

## Export (`Export.cs`)

- **PNG** — renders a page through `PageRuntime.RenderExport`, optionally compositing the background.
- **PDF** — `Export.cs` contains a small PDF writer (objects, pages, image XObjects) for one page, several pages or
  a whole journal.
- **PowerPoint** — `.pptx` files are produced as OOXML packages (presentation, slides, layouts, relationships,
  embedded PNGs) without requiring Office.

## UI layer

`MainForm` is split across several `partial` files:

| File | Responsibility |
|---|---|
| `App.cs` | Window shell, view state, navigation, timers, global hotkeys |
| `Views/AppCanvas.cs` | Page canvas: pointer input, stroke preview, selection handles, floating clips, zoom/pan |
| `Views/AppJournal.cs` | Journal view: page thumbnails, butterfly/grid transitions |
| `Views/AppShelf.cs` | Library shelf: journal cards, covers, drag-to-reorder |
| `Views/LibrarySheets.cs` | Templates, clips and page-background pickers |
| `Views/ColourStudio.cs` | Colour studio and palette editing |
| `Views/ExportSheet.cs` | Export and share sheet |
| `Views/Presentation.cs` | Full-screen presentation mode |
| `Views/SettingsSheet.cs` | Settings, recently deleted, help sheet |
| `Views/CoverSheet.cs`, `Views/TextEditor.cs` | Cover picker and text object editor |
| `Views/AppDialogs.cs` | Modal sheets: prompts, confirmations, context menus |
| `UI/Sheet.cs`, `UI/Theme.cs` | Borderless sheet base class, theme tokens and custom-painted controls |

Views never touch files directly; they go through `Core` services.

## Self-test (`SelfTest.cs`)

`Folio.exe --selftest` builds a temporary library and a real `MainForm`, then drives the engine and the window
programmatically. It covers brush physics, colour mixing, undo/redo determinism, templates, clips, crash recovery,
autosave, the main window input paths and PNG/PDF/PPTX exports, writing a human-readable report
(`folio-selftest.txt`) and returning exit code `0` on success.

## Design rules of thumb

- Keep the app dependency-free and offline.
- UI strings are currently Portuguese; keep them in the view layer so localisation stays possible.
- New persistent state must be optional/versioned in `Models.cs` so older libraries keep loading.
- Every engine change should keep `--selftest` green, and new engine behaviour should come with a check.
