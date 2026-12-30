# Right-click menus · 7 of 7

[Compare A, B and C in sync](Compare-ABC.mp4)

Each design shows the same two interactions. Right-click the Island and choose Drop Tray. Right-click Ridge.jpg and choose Copy path. The tray confirms the copy, then clicking outside returns to the compact player. The file and clipboard action are simulated.

## A · Floating list

A vertical list opens near the pointer. File actions use the same layout, with Remove separated at the bottom. Keep the menu inside the active monitor’s work area.

![Floating list](A-List.gif)

## B · Merging bubbles

Keep the earlier B + D workspace interaction. Labeled circles separate from the Island. Selecting Drop Tray pulls the circle back into the Island before the file list expands. This version extends the same behavior to individual files.

![Merging bubbles](B-Orbs.gif)

## C · Inline actions

The player expands to reveal a row of workspace tools. Right-clicking a file keeps it selected and temporarily replaces the other rows with four commands. The preview stays visible. Restore the list and scroll position after selection or dismissal.

![Inline actions](C-Inline.gif)

## Interaction notes

The previously approved workspace menu remains the baseline until a new selection is made. The existing workspace commands are Drop Tray, Transfers, Pinned item and Quick Capture. Preserve the dedicated menus for text editing and providers. Support Shift+F10, keyboard focus, Escape, reduced motion and fallback placement at display edges. Remove means taking an item out of the tray and must leave the source file intact. Offer Copy path only for an item with a known local path. Confirm copying only after the clipboard write succeeds.

These previews do not change the Windows app.
