# DESIGN.md — G-Code Study Lab

## 1. Product Identity & Reference Grounding
- **Product:** G-Code Study Lab (Windows Desktop Standalone App)
- **Platform:** `.NET 10` WPF (`net10.0-windows`, single-file `.exe`)
- **Tone & Feel:** Calm, approachable drafting-table engineering study utility. Plain, trustworthy, and effortless to read for students learning CNC G-code line by line.
- **Real-World References:**
  - Classic drafting graph paper & engineering toolpath viewers (white canvas, subtle hairline grid, crisp axis ticks).
  - Clean desktop study/code editors (quiet light chrome, clear monospace editor with line-number gutter, plain-English inspector below the graph).

## 2. Color System (60-30-10 Rule)
- **Canvas / Graph Background (60%):** `#FFFFFF` with subtle `#F1F5F9` minor grid and `#E2E8F0` major grid.
- **Surface / Chrome / Toolbar (30%):** `#F8FAFC` / `#F1F5F9` with crisp `1px` `#CBD5E1` / `#E2E8F0` dividers.
- **Functional Accents (10%):**
  - Cutting feed (`G01`/`G02`/`G03`) & primary Play button: `#2563EB`
  - Rapid travel (`G00` dashed line): `#D97706`
  - Active selected line highlight & toolhead marker: `#0D9488`
  - Warnings / errors / missing parameters: `#DC2626`
  - Safe / spindle active indicators: `#16A34A`
- **Text:** Primary `#0F172A` | Secondary `#475569` | Muted `#64748B`

## 3. Typography (Max 2 Families)
- **UI & Explanations:** `Segoe UI` — weights `400/600`
- **Code & Coordinates:** `Cascadia Mono, Consolas, Courier New` — tabular alignment for line numbers, G-code, and live DRO readouts.

## 4. Materiality, Layout & Motion
- **Surface Style:** Flat light surfaces with crisp `1px` hairline dividers; zero drop-shadow clutter.
- **Border Radius:** `4px` buttons/inputs/chips, `0px` split panes.
- **Spacing Grid:** `4px/8px` spacing rhythm.
- **Focused Richness:** The live toolpath canvas (adaptive grid, dashed rapid legs, solid cuts, active teal highlight, smooth toolhead marker with coordinate tag).
- **Motion:** Purposeful 60 FPS toolhead animation along the active segment during Play; zero idle decorative loops.

## 5. Explicit "Do NOT Do" List
- No dark neon cyberpunk theme, unmotivated gradients, glowing borders, or background blobs.
- No card-inside-card nesting or floating eyebrow pills.
- No buzzwords, filler greetings, or fake vanity stats.
- No intimidating CNC controller clutter (no spindle override dials, offsets matrix, or alarm consoles).
