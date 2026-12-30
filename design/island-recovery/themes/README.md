# Themes and personalization · 6 of 7

**Approved A + B + C** · [Watch the full interaction](Sutra-Themes-ABC.mp4). Keep the floating Desktop preview editor alongside the gallery and live editor. Support named presets without overwriting built-in themes.

## Gallery and live editor A + B · Archived comparison

[Watch the Settings walkthrough at 60 fps](Sutra-Themes-AB.mp4)

Choose OLED black, enable the album backdrop and select Customize. The gallery preview moves into Compare mode, where the compact and expanded players update together. Adjust backdrop intensity to 88%, choose a peach accent and save the result as Afterglow. The gallery shows the new preset alongside the original OLED black theme. This concept keeps the whole flow in Settings and simulates saving.

## Combined A + B + C · Approved

[Watch the 17-second walkthrough at 60 fps](Sutra-Themes-ABC.mp4)

| Start | Interaction |
| --- | --- |
| 0:00 | Choose OLED black in the gallery. Enable the optional album backdrop. |
| 0:03 | Select Customize. The same preview moves into Compare mode. Adjust backdrop intensity from 34% to 88% and choose a peach accent. |
| 0:09 | Enter Desktop preview. Open the floating controls, switch to mint and expand the player to check legibility. |
| 0:14 | Select Done. The toolbar confirms the save and the compact player remains visible. |

Keep the same draft across all three views. In the proposed design, Done commits the changes and Escape restores the previous theme. The video simulates saving and playback.

## Individual layouts

[Watch the synchronized comparison](Compare-ABC.mp4)

These are design previews for the Appearance settings. They use the same OLED black base, optional album backdrop and sample player. The examples reset when the animations loop.

## A · Theme gallery

Pick a preset below a wide live preview. The demo tries Light and Midnight, returns to OLED black and turns the album backdrop on and off. Each tile shows the idle clock while the main preview shows the player.

![Theme gallery](A-Gallery.gif)

## B · Side-by-side editor

Use the existing live preview panel in Compare mode. Adjust the album backdrop intensity, try a new accent and see the compact and expanded players respond together. A track change shows how the background follows the artwork while the manual accent stays fixed.

![Side-by-side editor](B-Split.gif)

## C · Desktop palette

In Desktop preview, open the floating controls, turn on the album backdrop and choose a mint accent. Expand the player to inspect it over the current wallpaper. Done closes the palette. The palette is only visible during editing.

![Desktop palette](C-Desktop.gif)

## Implementation notes

Preserve existing theme choices. Keep the base theme, album backdrop and accent independent. With OLED black selected and the backdrop off, use solid #000000. When enabled, blur colors from the current cover inside the player and restore the base on missing artwork. Maintain legibility across light and dark surfaces. Preview temporary changes and let Escape cancel them. A backdrop intensity control and the floating editor require new implementation.
