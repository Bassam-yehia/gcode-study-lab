# G-Code Study Lab

A lightweight Windows desktop app for studying CNC G-code interactively. Every keystroke updates the 2D toolpath graph immediately, and every line is explained in plain English word by word.

Built for learning and classroom study rather than machine control.

## Download (Windows 10/11 64-bit)

- **[Standalone EXE (no setup or .NET install required)](https://github.com/Bassam-yehia/gcode-study-lab/releases/latest/download/G-Code-Study-Lab-Standalone-win-x64.exe)** — Download and double-click to run on any 64-bit Windows PC.
- **[Lightweight EXE (requires .NET 10 Desktop Runtime)](https://github.com/Bassam-yehia/gcode-study-lab/releases/latest/download/G-Code-Study-Lab-Lightweight-win-x64.exe)** — Smaller download (~350 KB) if you already have .NET 10 installed.

All releases: [Releases Page](https://github.com/Bassam-yehia/gcode-study-lab/releases)

![G-Code Study Lab](docs/screenshot-main.png)

## Features

- **Live auto-drawing graph:** Updates on every keystroke with adaptive grid spacing, dashed amber rapid moves (`G00`), solid blue cutting moves (`G01`/`G02`/`G03`), drill hole markers (`G81`/`G83`), and a teal active-line highlight with a live `(X, Y) Z` toolhead label.
- **Interactive viewport:** Scroll to zoom toward the cursor, drag to pan, click any drawn segment to jump to its line in the editor, and toggle `Auto-fit` or click `Fit View`.
- **Plain-English line-by-line explanations:**
  - **Current Line tab:** Clear summary sentence, category badge, warning banner for incomplete/invalid lines, and word-by-word breakdown (`G01`, `X`, `Y`, `Z`, `I`, `J`, `R`, `F`, `S`, comments).
  - **All Lines tab:** Full program table synchronized with both the editor caret and graph highlight.
  - **Code Glossary tab:** Searchable reference for common G-codes, M-codes, and parameters. Double-click any row to insert its example into the editor.
- **5 built-in study lessons:**
  1. First Square (`G00` & `G01`)
  2. Rounded Corners (`G02` & `G03` arcs + full 360° circle)
  3. Absolute vs Relative (`G90` & `G91`)
  4. Triangle & Z-Depth
  5. Drill Pattern (`G81`)
- **Step & play animation:** Step line-by-line (`Prev` / `Next` or `Alt+Up` / `Alt+Down`) or animate the toolpath continuously with `Play` at `0.5x`, `1x`, or `2x` speed.
- **Quick Insert chips:** One-click starter snippets for `G00`, `G01`, `G02`, `G03`, `G90`, `G91`, `M03`, and `M30`.
- **Smart multi-line paste:** Automatically preserves line breaks and splits flattened single-line G-code into clean lines when pasted from websites, PDFs, or chat.
- **File support:** Open and save `.nc`, `.gcode`, `.ngc`, `.tap`, and `.txt` files.

## Project Structure

```text
gcode-study-lab/
├── GCodeStudyLab.sln
├── DESIGN.md
├── LICENSE
├── docs/
│   └── screenshot-main.png
├── src/
│   └── GCodeStudyLab/
│       ├── Assets/app.ico
│       ├── Controls/
│       │   ├── EditorGutter.cs
│       │   └── ToolpathCanvas.cs
│       ├── Engine/
│       │   ├── GCodeDictionary.cs
│       │   ├── GCodeParser.cs
│       │   ├── GCodeTextFormatter.cs
│       │   └── StudyExamples.cs
│       ├── Models/
│       │   └── GCodeModels.cs
│       ├── App.xaml / App.xaml.cs
│       └── MainWindow.xaml / MainWindow.xaml.cs
└── tests/
    └── GCodeStudyLab.Tests/
        └── Program.cs
```

## Build & Test from Source

Requires Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# Run parser unit tests (19 tests, zero external NuGet packages)
dotnet run --project tests\GCodeStudyLab.Tests\GCodeStudyLab.Tests.csproj

# Run the desktop app
dotnet run --project src\GCodeStudyLab\GCodeStudyLab.csproj

# Publish standalone single-file EXE (bundles .NET 10 runtime)
dotnet publish src\GCodeStudyLab\GCodeStudyLab.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o release\standalone

# Publish lightweight single-file EXE (requires .NET 10 Desktop Runtime)
dotnet publish src\GCodeStudyLab\GCodeStudyLab.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o publish
```

## License

MIT License — see [LICENSE](LICENSE).
