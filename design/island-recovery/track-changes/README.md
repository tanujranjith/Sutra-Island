# Compact track transitions

These silent OLED previews cycle through the same three sample tracks at an accelerated pace. They illustrate what happens when the current track changes. No separate activity bubble is created.

### A · Roll
Keep the pill fixed and roll the artwork and text upward.

![Roll](A-Roll.gif)

### B · Spotlight
Briefly widen the pill for larger artwork, track details and the app name.

![Spotlight](B-Spotlight.gif)

### C · Stack
Show the previous track dimmed above the new one, then collapse to the current track.

![Stack](C-Stack.gif)

### Approved D · Horizontal slide
Artwork and text slide left together. Keep the waveform and duration in place.

![Horizontal slide](D-Horizontal.gif)

[60 fps video](D-Horizontal.mp4)

D is approved. A, B and C are archived alternatives. B and C would require new resizing behavior. Repeated metadata updates for the same track should not restart the transition.
