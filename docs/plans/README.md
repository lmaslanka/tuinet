# Roadmap plans

One plan per gap found in the 2026-10-03 review. Priority 1 is next.

| # | Plan | Type | Effort | Priority |
|---|---|---|---|---|
| 01 | [Grapheme clusters](01-grapheme-clusters.md) ✅ done | hole | L | 1 |
| 02 | [Suspend and resume (Ctrl+Z)](02-suspend-resume.md) ✅ done | hole | S | 4 |
| 03 | [End-to-end tests in the repo and CI](03-e2e-tests-in-repo.md) ✅ done | hole | S | 3 |
| 04 | [Release pipeline and API hygiene](04-release-pipeline.md) ✅ done | hole | S | 3 |
| 05 | [Mouse support in widgets](05-mouse-helpers.md) ✅ done | hole | M | 4 |
| 06 | [Mixed-style text](06-styled-text.md) ✅ done | missing | M | 2 |
| 07 | [Scrollbar](07-scrollbar.md) ✅ done | missing | S | 5 |
| 08 | [Multi-line text editing](08-text-area.md) ✅ done | missing | L | 5 |
| 09 | [Common widgets (overview)](09-more-widgets.md) ✅ done | missing | — | 5 |
| 09a | [Popup and placement](09a-popup.md) ✅ done | missing | S | 5 |
| 09b | [Tabs](09b-tabs.md) ✅ done | missing | S–M | 5 |
| 09c | [Sparkline and bar chart](09c-sparkline-barchart.md) ✅ done | missing | M | 5 |
| 09d | [Menu, fuzzy matching, command palette](09d-menu-fuzzy-palette.md) ✅ done | missing | M | 5 |
| 09e | [Tree view](09e-tree-view.md) ✅ done | missing | M–L | 5 |
| 10 | [Inline mode](10-inline-mode.md) ✅ done | missing | M | 4 |
| 11 | [Title, clipboard, cursor shape, hyperlinks, kitty keyboard](11-terminal-extras.md) ✅ done | missing | S–M each | 5 |
| 12 | [Erase with escape codes](12-erase-sequences.md) ✅ done | performance | S | 4 |
| 13 | [Left/right scroll margins](13-left-right-margins.md) ✅ done | performance | M | 6 |
| 14 | [Repeat-character sequence](14-repeat-glyph.md) ✅ done | performance | S | 7 |
| 15 | [Main-loop and focus helpers](15-loop-and-focus-helpers.md) ✅ done | nice to have | S | 6 |
| 16 | [Test helpers for library users](16-test-helpers.md) ✅ done | nice to have | S | 6 |
| 17 | [Docs, gallery, comparison benchmarks](17-docs-and-comparisons.md) ✅ done | nice to have | M | 6 |

## 0.2: forms, layout and feedback

Picked on 2026-11-05 for business apps. Plan 18 (images) was dropped, so the numbers continue at 19. Work order:
20c → 20b → 19a → 19b → 20a → 19c.

| # | Plan | Type | Effort | Priority |
|---|---|---|---|---|
| 19a | [Radio group](19a-radio-group.md) ✅ done | missing | S | 2 |
| 19b | [Slider and number input](19b-slider-number-input.md) ✅ done | missing | M | 3 |
| 19c | [Date input and calendar](19c-date-input-calendar.md) ✅ done | missing | M–L | 4 |
| 20a | [Resizable split panes](20a-split-panes.md) ✅ done | missing | M | 5 |
| 20b | [Toasts](20b-toasts.md) ✅ done | missing | S–M | 2 |
| 20c | [Key hints and status bar](20c-key-hints-status-bar.md) ✅ done | missing | S | 1 |

## Dates and times

Added on 2026-12-11 for the non-goals of 19c that forms need. Work order: 19e → 19d. Time zones are out on
purpose and won't be planned: dates and times stay wall-clock values, and any zone conversion is the app's job.

| # | Plan | Type | Effort | Priority |
|---|---|---|---|---|
| 19d | [Date range input](19d-date-range.md) ✅ done | missing | M–L | 2 |
| 19e | [Time of day input](19e-time-input.md) ✅ done | missing | S–M | 1 |

Ground rules for every plan: 0 bytes allocated per steady-state frame, bytes written per frame as a
product metric, AOT/trim clean, stateless `readonly ref struct` widgets with app-owned state, and no
retained widget tree or focus manager.
