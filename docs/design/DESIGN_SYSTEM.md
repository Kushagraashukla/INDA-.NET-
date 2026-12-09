# Design system — THE COMMAND LEDGER

Status: v1.0 — 2026-12-09. Source of truth: `src/Inventory.Desktop/Theme/*.xaml` and `Views/Components/*`.

## 1. Character

Institutional, disciplined, calm, precise. Deep forest green for authority, warm ivory paper for records,
stone rules for structure, antique brass only as a thin accent (active indicator, focus ring, section
overlines). No camouflage, no weapon imagery, no insignia, no gradients, no glass, no animation beyond
progress indication.

## 2. Colour (role-named tokens; light theme is primary)

| Token | Light | Dark | Use |
|---|---|---|---|
| `Brush.Canvas` | #F4F1E8 ivory | #151A17 | window background |
| `Brush.Surface` | #FFFEFB | #1C221E | panels, tables, inputs |
| `Brush.SurfaceSubtle` | #F0ECE1 | #232A25 | table header, review header |
| `Brush.Border` / `BorderStrong` | #DCD5C6 / #B9B09D | #323B35 / #4A554D | rules, outlines |
| `Brush.Text` / `TextSecondary` / `TextTertiary` | #1E2320 / #4A514C / #646A65 | #ECE9E0 / #BCC0B8 / #9AA097 | graphite text |
| `Brush.Primary` | #1F3D2C forest | #3B6A4D | primary buttons, selected chips |
| `Brush.Rail` | #18291F | #101511 | command rail, identity panel |
| `Brush.Brass` / `BrassText` | #A27F33 / #7A5D1C | #C9A55A / #D9B871 | accent rules / overlines |
| `Brush.Focus` | #8A6A1F | #D9B871 | focus ring |
| `Brush.Success` / `Warning` / `Danger` / `Info` / `Neutral` (+ `Tint`, `Border`) | #25633A / #80530A / #A0262A / #2C5571 / #525852 | lighter equivalents | status (always with icon + word) |

Contrast ratios (computed with the WCAG relative-luminance formula):

| Pair | Ratio | Requirement |
|---|---|---|
| Text on Canvas | 14.1 : 1 | 4.5 |
| TextSecondary on Surface | 8.1 : 1 | 4.5 |
| TextTertiary on Canvas | 4.9 : 1 | 4.5 |
| White on Primary (buttons) | 11.9 : 1 | 4.5 |
| BrassText (overlines) on Surface | 6.1 : 1 | 4.5 |
| Success / Warning / Danger / Info text on own tint | 6.0 / 5.8 / 6.0 / 6.6 : 1 | 4.5 |
| Rail text / muted rail text on Rail | 12.4 / 7.1 : 1 | 4.5 |
| Focus ring on Canvas | 4.5 : 1 | 3 (non-text) |
| Input border on Surface | 3.5 : 1 | 3 (non-text) |
| Dark theme: text on canvas / white on primary | 14.5 / 6.3 : 1 | 4.5 |

Brass `#A27F33` is decorative only (rules, indicator bars), never text.

## 3. Typography

- Family: **Segoe UI**, fallback **Nirmala UI** for Devanagari (`Font.Ui`); `Cascadia Mono / Consolas` for
  record numbers and serials (`Font.Mono`); icons from **Segoe MDL2 Assets** (built into Windows).
- Scale (at 100 %; multiplied by 1.15 / 1.30 for Large / Extra large): Caption 12 · Body 14 · Subtitle 16
  semibold · Title 20 semibold · Page title 26 semibold · Display 32 semibold (figures).
- Tabular numerals for quantities (`Text.Figure`); overlines are small semibold brass labels for grouping.

## 4. Spacing, shape, elevation

4-px grid. Page padding 32/24; panel padding 20/16; field gap 16; section gap 24. Control height 36, large 44,
table row 40. Radii: controls 4, panels 6, badges 3. Elevation: borders do the work; one soft shadow for
dialogs and popups only.

## 5. Components

| Component | File | Behaviour |
|---|---|---|
| Command rail + nav item | MainWindow.xaml (`RailItem`) | grouped, active brass bar, accessible names |
| Top bar | MainWindow.xaml | working unit picker, refresh, preferences, connection chip, account menu, window buttons |
| Page header | MainWindow.xaml | breadcrumb (when informative), title, one-line purpose, back |
| Notification strip | `MessageBar` bound to `StatusFeed` | last outcome persists until dismissed |
| MessageBar | Components.cs / Components.xaml | icon + title + why + next + reference; severity colours; collapses when empty |
| StatusBadge | StatusBadge.cs | tone + glyph + translated word for every backend status |
| StatePanel | Components.cs | loading / empty (with next step) / error (with retry) for every data region |
| Pager | Components.cs | "Showing 1–50 of 230", previous/next |
| MetricTile | Components.cs | one operational question, opens the list behind it; "—" when unknown |
| FormField | Components.cs | label, "(optional)", hint, error, input |
| Fact | Components.cs | label above value in detail panels |
| Workflow frame | WorkflowPages.xaml (`WorkflowFrame`) | step indicator, error summary, review, result |
| Dialog | DialogWindow.xaml | confirm (facts + consequence), prompt (required / type-to-confirm / password); destructive variant starts on Cancel |
| Buttons | Controls.xaml | Primary (one per region), Secondary, Subtle, Danger, DangerOutline, Icon, Link, Segment |
| Inputs | Controls.xaml | TextBox (placeholder via Tag), PasswordBox, ComboBox, DatePicker (no English-only watermark), CheckBox |
| Data table | Controls.xaml (`DataGrid`) | horizontal rules, quiet header, hover and selected rows, sort marks |

## 6. Patterns

- **Forms**: labelled fields (label always visible, placeholder never replaces it), optional marked, inline
  error + summary at the top on review.
- **Tables**: left-aligned text, figures in tabular numerals, status column as badges, double-click/Enter opens.
- **Alerts**: info (blue-slate), success (green), warning (amber), error (red) — each with its own glyph.
- **Navigation**: group label (muted), items with icon + text; no hover-only affordances.
- **Confirmation**: consequential actions list the affected record and the consequence; restore requires typing
  the file name (same rule the API enforces).

## 7. Localization and preferences

`Localization/Strings.en.json` and `Strings.hi.json` (same keys, verified by tests; placeholders checked).
Language, text size and theme are per Windows user (`%LOCALAPPDATA%\InventorySystem\Desktop\preferences.json`)
and apply immediately. Dates and numbers use en-IN conventions; Hindi month names in Hindi mode. Record data
(names, codes, numbers) is shown as stored; lookup values use their Hindi name when one exists.
