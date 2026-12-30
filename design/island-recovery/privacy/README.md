# Privacy indicators · 4 of 7

Approved C · Inline icons. A and B are archived alternatives. Use a distinct icon for each active sensor. Hover or keyboard focus reveals the app and sensor, then leaving restores the track. No separate orb or extra row.

[Compare the three animations](Compare-ABC.mp4)

All three concepts use the same example. During playback, Discord starts using the microphone, Teams starts using the camera and OBS Studio begins recording the screen. Each indicator disappears when its activity ends.

## A · Dots

Hover the dots to reveal a narrow row of labels. This keeps the compact player small. Identifying the apps would take another interaction.

![Inline dots](A-Dots.gif)

## B · Privacy orb

The ring around the shield gains a segment for each activity. Hover to merge the orb into the Island, then expand the player to show each active input and its app together. Moving away reverses the transition.

![Shield merging with the player](B-Orb.gif)

## C · Inline icons

Hover each icon to see the corresponding app and activity in place of the track title. The waveform stays visible. Moving away brings back the artwork and track details.

![Inline source inspection](C-Icons.gif)

## Implementation notes

These are design previews. The Windows privacy service currently checks camera and microphone activity. Show an unknown app label when Windows cannot identify the source. Screen recording is simulated here and needs a reliable recording signal. Opening a capture app alone does not establish that recording is active. Provide text equivalents for every indicator and expose hover details to keyboard users.
