# Stats native interface

Visual authority: the original Stats popovers in `reference/popups.png`, plus `upstream/Kit/constants.swift` and the module popup implementations. This is a port of an established interface, not a new visual direction.

The user's later screenshot (`reference/taskbar-target.png`) is binding for the primary surface: a compact horizontal strip embedded in the Windows taskbar, rather than separate metric tray icons or a permanently open dashboard. Use two-row CPU/GPU graphs, memory, CPU/GPU temperature, and throughput values. Click a region to expand its detail popup. Taskbar theme follows the Windows taskbar theme independently of the optional main window. Preserve the taskbar's actual background through per-pixel alpha composition; do not paint a flat backplate. Use grayscale antialiasing for text on that unknown background, with a near-transparent alpha-1 surface to retain a continuous click target across module gaps.

- Mode: Operate. Small, persistent system utility; information density and quick inspection dominate.
- Typeface: Segoe UI, 12–14 DIP body, 11 DIP metadata, tabular numerical data, 24–30 DIP gauge values.
- Light palette: background #F5F5F7, surface #FFFFFF, primary #202124, secondary #686B73, divider #E6E7EB.
- Dark palette: background #222326, surface #2C2D31, primary #F3F3F5, secondary #B4B5BC, divider #45464C.
- Series: user/download #0085FF; kernel/upload #FF375F; memory #0085FF; core bars #23BAC4. No synthetic history.
- Popovers: 320 DIP wide, 10 DIP outer rounding, 16 DIP content margins, thin dividers, header with module identity and settings action. Center taskbar popovers horizontally over the clicked point, above the taskbar with an 8 DIP gap. Clamp to the clicked monitor's work area and preserve the original anchor during module navigation. Convert no physical click coordinates through a global DPI factor; place the HWND in screen pixels. Keep initial frames fully transparent until measurement and final placement finish; never expose a temporary window in the top-left corner. Scroll vertically on small displays; Escape and outside click dismiss an unpinned popup.
- Main window: native resizable frame, quiet left module navigation, single selected module detail, same reusable module content as the tray popup. Overview follows the original combined-module vertical layout.
- Reusable components: vector module glyph, ring gauge, filled history plot, processor bars, label/value row, process table. All controls remain keyboard accessible.
- Windows adaptations: notification-area icons replace macOS menu-bar items; process usage is normalized to total CPU capacity; Windows physical-memory semantics replace macOS app/wired/compressed categories; disk I/O is explicitly aggregate while capacity is per volume.
