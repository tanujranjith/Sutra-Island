# Sutra Island design recovery

This branch preserves the design decisions and available preview material from the post-1.12 design review. The source code at its base is the shared v1.12.0 release. The recovered Windows code, including the alarm checkpoint, is on [design/flow-dictation](https://github.com/tanujranjith/Sutra-Island/tree/design/flow-dictation). These branches still need reconciliation and Windows testing.

**Approved converter** — [Command palette animation](convert/Command-Palette.gif) · [60 fps](convert/Command-Palette.mp4)

Keep conversion in the command palette. Typing `12 in` reveals several units. Completing `12 in to cm` narrows the list to one result. Enter copies the selected result with a brief confirmation. Escape returns to the palette. This supersedes the separate orb concepts. The revised interaction still needs implementation.

## Approved behavior
* [Right-click B](right-click/B-Orbs.gif) uses labeled bubbles for both the Island and individual tray files. Merge the selected bubble before opening its tool or performing its action. Keep text editing and provider menus intact. Remove only takes an item out of the tray.
* [Themes A + B + C](themes/Sutra-Themes-ABC.mp4) combines the preset gallery, live compact and expanded previews and a floating editor in Desktop preview. Keep one draft across all three. Save named presets in the gallery. Preserve solid OLED black independently of optional album blur and accent colors.
* [Startup and shutdown A](startup/A-Point.gif) grows a point at the saved position into the Sutra logo and then the compact Island. Reverse on normal quit. Respect reduced motion and fullscreen suppression. Skip the animation for system or updater exits.
* [Privacy C](privacy/C-Icons.gif) keeps active sensor icons inside the compact Island. Hover or focus an icon to see the app and sensor in place of track details. Keep playback running and restore the media details on exit. Show recording only with a confirmed recording signal.
* [Placement C](placement/C-Adjust.gif) uses free placement in edit mode, side handles, live dimensions and a position lock. Done saves size and position for the display. Keep clicks available for dashboard expansion. Magnetic snapping and the grid picker are archived alternatives.
* [Multi-monitor behavior](multi-monitor/README.md) defaults to A, following the active window. Settings also offers B, home display with clocks on secondary displays, and C, synchronized players on all displays. Expand on one display at a time. Respect fullscreen independently and keep alerts singular.
* [Fullscreen and gaming A + B](fullscreen-access/README.md) uses [collapse to a point](fullscreen/Inner-Display.gif) with no persistent handle. Hover at the top center for about 300 ms to reveal the compact pill, click to expand and move away to dismiss. The configured Expand or collapse shortcut (Ctrl + Alt + Space by default) toggles the dashboard directly. Disable edge hover when the game captures the pointer. Volume changes briefly open the level bar at the same point. Native changes and Windows validation pending.
* [Concurrent activities A + C](concurrent-activities/Stack-to-Row.gif) stack by default, then open into a straight horizontal row on hover. Settings → Live activities → System also offers an always-visible row. Preserve the selected activity and all ongoing progress.
* [Compact idle A](compact-idle/A-Clock.gif) shows the Sutra logo and time in a small OLED-black pill when there is no media session. Click to open the approved Quick Actions dashboard. Paused media keeps its player. Native implementation pending.
* [Quick Action editor C](shortcut-editor/C-Drag.gif) expands a drawer above the footer. Drag an available action onto a slot to replace it. Return the displaced shortcut to the drawer. Keep the other three slots in place. Native implementation pending.
* [Idle layout B](idle/B-Shortcuts.gif) shows four customizable quick actions in the expanded player area only when there is no media session. Keep paused sessions visible and the dashboard fixed. Native implementation pending.
* [Long titles A](long-titles/A-Scroll.gif) scroll once horizontally only when the compact title overflows. Keep the artist and status indicators stationary. Flatten multiline media metadata before layout in every player. Use an ellipsis for reduced motion and expanded titles.
* [Playback controls](playback-hover/Expanded-Only.gif) appear only in the full Expanded B dashboard. Preserve compact track information and transition D. No inline hover controls or intermediate mini player.
* [Compact track transition D](track-changes/D-Horizontal.gif) slides artwork, title and artist left together. Keep pill dimensions, waveform and duration positions fixed. Update colors and duration with the incoming track. Native animation pending.
* [Seeking A + B](seeking/Seek-AB.gif) thickens the seek bar on drag, tracks the pointer with a timestamp and reveals an inline precision ruler on hold. Release restores media information without resizing. Only enable for seekable sessions. Native redesign pending.
* [Media switcher B](media-sources/B-List.gif) replaces the player with an inline session list. Keep the dashboard size fixed. Show artwork, source and playback status. Selecting a session restores its controls without changing playback. Native implementation pending.
* [Performance A + C](performance/Performance-AC.gif) opens three graphs above the footer. Select a graph to expand its 30-second history, switch metrics inline and use the grid control to return. Keep the dashboard visible. Native implementation pending.
* [Battery A + C](battery/Battery-A-C.gif) uses a slim drawer above the footer with individual charge rings for the laptop, earbuds and case. Group AirPods together. Show charging or available runtime and preserve the dashboard. Native redesign pending.
* [Wi-Fi A](wifi/A-Strip.gif) opens a horizontal saved-network drawer above the footer. Keep the full dashboard visible, confirm connection status and retain Windows settings access. No floating bubble. Native switching pending.
* [Expanded B with weather](weather/Dashboard-B.gif) is approved. Keep weather beside the clock, expand hourly details above the footer and preserve media and system metrics. Offer Continue listening for resumable sessions only. No weather bubble. Native implementation pending.
* [Meeting bubble](meetings/Meeting-Bubble.gif) appears only for imminent or active meetings. On hover, merge before expanding to show details, music and Join when available. Detach on exit and remove on cancellation or end. The demo lead time is illustrative. Native implementation pending.
* [World Clocks B](world-clocks/B-Dials.gif) uses animated analog dials with day and night faces, digital times and date offsets. Drag one slider to compare all cities and select Now to return to live times. Windows redesign pending.
* [Emoji picker B](emoji/B-Grid.gif) opens directly into a searchable OLED-black category grid with Ctrl+Alt+J by default. Support keyboard navigation and Enter to insert into the original field. Restore the previous Island view without a floating bubble. Windows redesign pending.
* [Screenshot B](screenshots/B-Markup.gif) opens inline markup after selection via Ctrl+Alt+S. Include pen, arrow, text, undo, save and copy. Confirm copying and restore the prior Island. No bubble. Windows implementation pending.
* [Quick Capture C](quick-capture/Shortcut-C.gif) opens directly from the configured shortcut (Ctrl+Alt+N by default). Recent notes sit beside the focused draft. Ctrl+Enter saves and restores the prior Island view. Keep unsaved drafts. No notes bubble. Reserve floating bubbles for ongoing activities.
* [Drop Tray C only](drop-tray/C-Preview.gif) — Merge the floating tray orb into the Island. Keep the file list on the left and the live preview with details on the right. Support drag in, drag out and quick copy. Exclude the thumbnail shelf. Native implementation pending.
* [Transfers A + B + C](transfers/Transfers-ABC.gif) — Hover the progress orb to merge before expanding. Show one file or a queue as needed. Preserve music controls. Offer cancellation during transfer, folder access on success and a brief green confirmation before returning to compact mode. Native implementation pending.
* [App launcher A + B + C](launcher/Launcher-ABC.gif) — Browse installed apps in a grid, filter to a list, and show one clear match inline. Use Windows app icons. Confirm launch and restore the compact Island. Native implementation pending.
* [Pinned shortcuts A + C](pins/Pins-AC.gif) — Drag to reorder, click a tile to replace it, and use minus to unpin. Done saves the changes and restores the palette home. Native implementation pending.
* [Command palette A + B + C](palette-home/Sutra-Palette-ABC.gif) shows pinned shortcuts above recent commands with their parameters. Typing replaces both sections with live search. Escape returns to the previous view. Native implementation pending.
* [Inline equation solver](algebra/Inline.gif) keeps input, live solution and copy confirmation on one line in the command palette. Roll the result when the equation changes. Native implementation is pending.

* [Calculator C](calculator/C-History.gif) stays in the command palette. Show the live result above recent expressions from this session. Selecting an expression restores it for editing. Confirm successful copies in green. Native implementation is pending.

* Compact Island supports pure OLED black and an optional soft wash of colors sampled from square album art. Preserve a fallback for missing artwork. Expanded layout B places media beside system details.
* Volume A + D keeps playback accessible when switching output and controlling master and per-app levels.
* Secondary activities detach into bubbles. Join the selected bubble to the main shape before expanding. Preserve media and ongoing tasks. Confirm completion briefly, then restore the previous view. Exclude live navigation on desktop.
* Retain the selected Assistant, Sutra Flow and dictation interactions, voice training during setup, quotes, workspace menu, settings preview and desktop size fitting. Recover the exact layouts from the original previews before shipping.
* Update recovery C + B uses a progress bubble and an actionable media shelf. Retry a failed download. Later keeps the staged update until session exit. Recheck it before explicit restart.
* Offline recovery C shows connection status in a bubble and the last weather reading in its expanded view. Retry manually or every ten seconds. Refresh after reconnect.
* Notifications A + C + D start with a private compact banner, count unseen arrivals and join into a mini inbox. Let people opt into message previews.
* Timer hover replaces the earlier stacked proposal. Merge in 180 ms, expand in 240 ms, reverse on leave. Keep pause, cancel and add-minute actions targeted to the selected timer.
* Alarms D + B + A combine immediate five-minute snooze and stop with a large clock and five- or ten-minute snooze choices on hover. Confirm the new ring time. Preserve other ringing alarms.
* Clipboard A + B + D is approved. Start with recent text, links and images, expand a side preview on hover and filter on typing. Copy only on explicit selection. Confirm the copy and show Ctrl+V. Preserve Windows clipboard history permissions and empty/error states. Use synthetic examples in previews.

* [Stopwatch orb](stopwatch/Orb.gif) is approved. Show a detached round stopwatch with animated hands. On hover, join the main pill in 240 ms before expanding over 320 ms. Keep media visible with elapsed time, Lap, Pause and the last split. Reverse on leave without resetting time. Native implementation pending.

* [Focus C](focus/C.gif) is approved. Hover the moon orb to merge it with the Island, then expand into a countdown, End session action and segmented timeline. Show the upcoming break separately. Keep the session running on pointer exit. Restore the previous focus setting when the session ends. The preview uses 25 minutes of focus and a five-minute break. Native timeline and break scheduling are pending.

## Recovery checkpoints

The following are local Git abbreviations, for locating work in the original checkout.

| Local commit | Change |
| --- | --- |
| 5fc5d4b | Desktop size fitting |
| 01e89fa | Update recovery |
| 4ad6d54 | Offline recovery |
| aa95661 | Notifications |
| 02e5c05 | Timer hover |

The timer checkpoint had a successful Release build and 1,043 passing automated tests. The alarm changes were uncommitted when the workspace disconnected. Verify the alarm build, preserve the local branch history, reconcile the clipboard changes below and run native Windows interaction checks before publishing.

## Clipboard A + B + D

The Windows command palette on this branch has compact history rows, a side preview, search and a copy confirmation. This source change needs a Windows build and interaction tests. Verify typing, empty results, Up/Down, Enter, mouse hover, copying links and images, restricted history, refresh and reopening. Verify that previewing alone leaves the system clipboard unchanged.

## Stopwatch concepts for review

| A · Quick strip | B · Lap ring |
| --- | --- |
| ![Quick strip](stopwatch/A.gif) | ![Lap ring](stopwatch/B.gif) |
| **C · Split history** | **D · Music and time** |
| ![Split history](stopwatch/C.gif) | ![Music and time](stopwatch/D.gif) |
