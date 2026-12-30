<div align="center">
  <img src="docs/banner.svg" alt="Folio — open-source handwriting notebook for Windows" width="100%">
</div>

<p align="center">
  <a href="https://github.com/Cesario-sgv/folio/actions/workflows/build.yml"><img src="https://github.com/Cesario-sgv/folio/actions/workflows/build.yml/badge.svg" alt="Build status"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-2ea44f?style=for-the-badge" alt="License: MIT"></a>
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 8">
  <img src="https://img.shields.io/badge/platform-Windows-0078D6?style=for-the-badge&logo=windows&logoColor=white" alt="Platform: Windows">
  <img src="https://img.shields.io/badge/C%23-12-239120?style=for-the-badge&logo=csharp&logoColor=white" alt="C# 12">
  <a href="CONTRIBUTING.md"><img src="https://img.shields.io/badge/PRs-welcome-brightgreen?style=for-the-badge" alt="PRs welcome"></a>
</p>

<p align="center">
  <strong>Folio</strong> is a free, open-source handwriting notebook for Windows.<br>
  Write, sketch, highlight and organise journals with natural ink tools — then export to PNG, PDF or PowerPoint.<br>
  <em>Your notes stay on your machine. No account, no cloud, no subscription.</em>
</p>

---

## 🖼️ Screenshots

<p align="center">
  <img src="docs/screenshot-ink.png" alt="Folio canvas: pen strokes, watercolour strokes and text on a dotted page" width="100%">
</p>

<table>
  <tr>
    <td width="50%"><img src="docs/screenshot-shapes.png" alt="Folio diagram tool: rectangles, circles, triangles, arrows and bullet text on a grid page"></td>
    <td width="50%"><img src="docs/screenshot-shelf.png" alt="Folio journal shelf with the sample journal cover"></td>
  </tr>
  <tr>
    <td align="center"><sub>Diagram tool, shapes and bullet lists on a grid page</sub></td>
    <td align="center"><sub>Journal shelf with the sample journal created on first launch</sub></td>
  </tr>
</table>

<p align="center"><sub>Real screenshots of the sample “Bem-vindo ao Folio” journal (light theme, Portuguese interface).</sub></p>

---

## Why Folio?

Most note apps feel like forms. **Folio feels like paper.** It was built around a simple idea: a pen that reacts
to how fast you move it, watercolour that mixes pigments instead of blending pixels, and a journal library that
never loses a stroke — even if the app is killed mid-sentence.

Everything is implemented from scratch in C# and .NET 8 with **zero external runtime dependencies**: the brush
engine, the shape recogniser, the tile-based page runtime, the PDF and PowerPoint writers, and the self-test suite.

> The app interface is in Portuguese (pt-PT); this documentation is in English so developers from anywhere can
> contribute.

## ✨ Features

### 🖋️ Ink that behaves like the real thing
- **Pen** with speed-sensitive width, tapered ends and a One Euro input filter for smooth, jitter-free strokes.
- **Pencil** with paper grain locked to the page — drawing twice over the same spot keeps the same texture.
- **Marker** with constant felt-tip width and a fine **Writing** nib for calligraphy.
- **Watercolour** that mixes pigments (yellow + blue really becomes green) and never darkens where a single stroke
  crosses itself.
- **Eraser**, **Smudge** (blend ink with your finger), **Fill** (tap inside a shape or drag a free area) and
  **Spotlight** (dim everything except the area you drag).
- **Diagram tool** that recognises shapes as you draw them: line, arc, circle, ellipse, triangle, rectangle,
  diamond, polygon, star and arrow. Loose scribbles stay ink.

### 📒 Journals, pages and templates
- Multiple journals with coloured or photo covers, organised on a shelf, grid or butterfly view.
- Built-in page templates — blank, ruled, grid, dots, planner and manuscript — plus **custom templates** made from
  any page.
- Duplicate, reorder, rename and delete journals and pages; deleted journals go to **Recently deleted** and can be
  restored for 30 days.
- A sample **"Bem-vindo ao Folio"** journal is created on first launch so there is something to play with.
- Autosave within one second, crash-safe atomic writes and a full per-page undo/redo history persisted to disk.

### 🧩 Objects on the page
- **Text objects** with Title, Body, Bullet and Checkbox styles (tick boxes directly on the page).
- **Photos** — import several at once, drag files onto the page, or paste from the clipboard.
- **Cut & Clips** — lasso or rectangle-select part of a page, move, resize, rotate, duplicate, and save reusable
  clippings (Ctrl+S) to drop on any page later.
- Precise manipulation: corner/edge handles, rotation snapping, alignment guides and arrow-key nudging.

### 📤 Sharing and export
- **PNG** — one page, with or without background.
- **PDF** — one page, several pages or a whole journal.
- **PowerPoint (`.pptx`)** — one slide per page, generated as valid OOXML with no Office installed.
- **Portable journals (`.folio`)** — export a whole journal as a single zip archive (pages, ink, tiles, thumbnails
  and custom templates) and import it on another computer.

### 🇵🇹 Interface
- Portuguese UI with **light and dark themes**, left-handed layout, reduced-motion mode, optional soft feedback sounds
  and a built-in help sheet (`F1`).
- Presentation mode (`F11`) for showing pages full-screen.

## 🧱 Tech stack

| Layer | Choice |
|---|---|
| Language | C# 12 |
| Runtime | .NET 8 (`net8.0-windows`) |
| UI | Windows Forms with custom-painted controls |
| Rendering | GDI+ (`System.Drawing`) canvas, tile cache and premultiplied-alpha bitmaps |
| Persistence | JSON metadata (`System.Text.Json`) + binary ink/history files + PNG/JPG tiles |
| Export | Custom PNG writer, hand-written PDF writer, hand-written OOXML `.pptx` writer |
| Dependencies | **None** at runtime — only the .NET 8 base libraries |

## 🚀 Getting started

### Requirements
- Windows 10 or 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (to build from source)

### Build and run from source

```powershell
git clone https://github.com/Cesario-sgv/folio.git
cd Folio
dotnet build Folio.csproj -c Release
.\bin\Release\net8.0-windows\Folio.exe
```

Or use the helper script, which wraps `dotnet build`:

```powershell
.\build.ps1
```

### Publish a single-file executable

```powershell
# Framework-dependent single file (requires .NET 8 Desktop Runtime)
.\build.ps1 -Publish

# Self-contained single file (runs on any Windows x64 machine)
.\build.ps1 -Publish -SelfContained -Runtime win-x64
```

The output is written to `dist\Folio.exe`.

## 🧪 Self-test

Folio ships with an acceptance suite that exercises the real engine and the real main window — ink physics, colour
mixing, shape recognition, persistence, crash recovery, autosave and all export formats:

```powershell
.\bin\Release\net8.0-windows\Folio.exe --selftest
```

The run writes `folio-selftest.txt` to the current directory and exits with code `0` when everything passes.
Current status: **38 passing, 0 failing** (covering brushes, journals, clips, templates, recovery, the main window
and PNG/PDF/PPTX export).

## ⌨️ Keyboard shortcuts

| Keys | Action |
|---|---|
| `Ctrl+Z` / `Ctrl+Shift+Z` or `Ctrl+Y` | Undo / redo |
| `Delete` | Delete the selection |
| `Ctrl+D` | Duplicate (floating clip or selected object) |
| `Ctrl+S` | Save the current floating clip to Clips |
| `Ctrl+V` | Paste an image from the clipboard |
| `1` – `0` | Select tools from the tray |
| `T` | Show/hide the tool tray |
| `Alt+click` or `I` | Eyedropper |
| `PageUp` / `PageDown` | Previous / next page |
| `G` | Grid view of pages |
| `+` / `-` / `Ctrl+0` | Zoom in / out / reset to 100% |
| Mouse wheel | Zoom around the pointer |
| `Space` + drag (or middle mouse) | Pan the page |
| Arrow keys | Move the selection (or scroll when zoomed) |
| `[` / `]` | Rotate the selection by 1° |
| `Shift` | Constrain angles, keep proportions or snap rotation to 15° |
| `F11` | Presentation mode |
| `F1` | Help and shortcuts |
| `Esc` | Go back / close the current sheet |

## 🗂️ Where your data lives

Everything is stored locally under `%APPDATA%\Folio`:

```text
%APPDATA%\Folio
├── Library.json                  # journals, clips, settings
├── Journals\<journal-id>\
│   ├── cover.jpg                 # optional photo cover
│   ├── journal.json
│   └── Pages\<page-id>\          # page.json, ink.bin, tiles/, thumb.jpg
├── Clips\                        # reusable clippings
├── CustomTemplates\              # custom page templates
├── RecentlyDeleted\              # recoverable journals (30 days)
└── folio-error.log               # written only if something goes wrong
```

## 🏗️ Project structure

```text
Folio/
├── src/
│   ├── Program.cs                # entry point, --selftest switch, crash logging
│   ├── App.cs                    # MainForm shell, views and navigation
│   ├── Core/                     # engine, rendering, persistence, export, self-test
│   ├── UI/                       # Sheet base class, theme and drawing helpers
│   └── Views/                    # canvas, journal, shelf, dialogs and sheets
├── docs/                         # banner and architecture notes
├── .github/                      # CI workflow, issue templates, PR template
├── build.ps1                     # build / publish helper
├── Folio.csproj                  # .NET 8 Windows Forms project
└── LICENSE                       # MIT
```

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for a tour of the engine and data formats.

## 🗺️ Roadmap

- [ ] Signed installer and GitHub Releases with a ready-to-run `Folio.exe`
- [ ] Run the self-test suite in CI and publish the report as an artifact
- [ ] More automated tests around the shape recogniser and PDF writer
- [ ] English UI localisation alongside Portuguese
- [ ] Improvements to accessibility and keyboard-only navigation
- [ ] Optional encrypted local backups of the journal library

Have an idea? Open a [feature request](https://github.com/Cesario-sgv/folio/issues/new/choose) — contributions of
every size are welcome.

## 🤝 Contributing

Contributions are what make open source great. Whether it is a bug report, a documentation fix or a new feature:

1. Read [CONTRIBUTING.md](CONTRIBUTING.md) for the development setup and guidelines.
2. Check the [open issues](https://github.com/Cesario-sgv/folio/issues) — issues labelled **good first issue** are a
   great place to start.
3. Open a pull request using the provided template.

This project follows the [Contributor Covenant Code of Conduct](CODE_OF_CONDUCT.md). To report a security issue,
please follow [SECURITY.md](SECURITY.md).

## 📄 License

Folio is released under the [MIT License](LICENSE). You are free to use, modify and distribute it, including for
commercial projects.

## 👤 Author

**Cesario E. Da Silva Singeve** — Senior C# / ASP.NET Core Developer · Luanda, Angola

[GitHub](https://github.com/Cesario-sgv) · [cesariosingeve@gmail.com](mailto:cesariosingeve@gmail.com)

---

<p align="center"><em>If Folio helps you, consider giving it a ⭐ — it helps other developers find the project.</em></p>
