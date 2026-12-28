# PeakVR

Play PEAK in VR as if it had been built for it: climb with your own hands, wear your stamina on your wrist, your items on your
belt and your backpack on your back.

Made for PEAK 3.2.0. Works with any headset that has an OpenXR runtime, such as SteamVR or Meta Quest Link.

## Install

1. You need [BepInEx 5](https://github.com/BepInEx/BepInEx) in your PEAK folder.
2. Download the latest version from [GitHub Releases](https://github.com/OWNER/REPO/releases/latest)
3. Open `PeakVR.zip` and drag its `plugins` folder onto the `BepInEx` folder.
4. Turn on your headset and start PEAK. The first time, it sets itself up and asks you to start PEAK once more.

PeakVR is not recommended to be used with other mods, as other mods may clash with PeakVR.

## Playing

| Do this | To |
| --- | --- |
| Squeeze a grip on rock, rope, vine or piton | Hold on, with all your weight on your hands. Pull yourself up, swing, or fling yourself off |
| Push the left stick while you hang from one hand or a rope | Swing. The rope swings with you |
| Click the left stick in and hold it, or pull it down on a wall | Slide down. Ropes work too, with the click |
| Press A while hanging, with the left stick pushed where you want to go | Dash along the wall, or straight up without the stick |
| Pull yourself over a ledge | Get up |
| Walk around your room, crouch or jump for real | Your scout does the same, legs included |
| Left stick / right stick | Move / turn |
| B / A | Crouch / jump |
| Swing your arms as if running, or click the left stick once | Run. The click lasts until you stop |
| Reach towards something that glows and squeeze the grip | Pick up, open, use. It comes to your hand from as far away as PEAK allows |
| Point at a kiosk, luggage or a friend and press X | Use it from where you are |
| Keep squeezing / let go | Hold an item / drop it, or throw it as hard as you swing |
| Grab the item with your other hand | Swap hands. You can hold one item, in either hand |
| Grab an item by any edge | Hold it that way round. Things you aim or read always sit by their handle |
| Trigger on the hand with the item / on the other hand | Use the item / its second use |
| Raise food to your mouth | Eat |
| Look down | See your tool belt, with your three items in it |
| Squeeze over an item on the belt / let go over the belt | Take it out / put it away |
| Reach behind your back and squeeze | Take your backpack off, by its handle |
| Let go behind your back / anywhere else | Put it back on / drop it |
| Hold an item in one of a backpack's see-through boxes until it turns yellow, and let go | Put it in |
| Reach for something in a backpack and squeeze | Take it out |
| Pull a trigger with that hand held out | Help a friend up. The hand has to be empty |
| Turn your other wrist towards you | See your stamina |
| Click the right stick | Ping |
| Y | Menu. The menu button or both sticks clicked together work too, if SteamVR lets them through |

The same list is in the game under **Settings > VR Controls**.

Everything can be changed under **Settings > VR**: seated play, thumbstick climbing, main hand, turning, comfort and more.
Climbing too heavy? Turn down **Body Weight While Climbing**. If hands stopping at walls gets in your way, turn off **Hands
Stop At Walls**. If your body hides your feet, raise **Move Body Back**. If you only want to pick up what you touch, set
**Pick Things Up** to **Only By Touching**.

## Playing with friends

Friends who have the mod installed, in VR or not, see your real head and hands. On a flat screen, VR will not automatically start.

## Working on it

- `Tools\Install.ps1` builds the mod and installs it, `-Remove` takes it out again, and `-Zip` makes `PeakVR.zip`. All three need the .NET SDK. Add `-Game "D:\...\PEAK"` if PEAK is somewhere else.
- After cloning, run `Tools\Publicize.ps1` once. It prepares the copies of PEAK's code the mod is built against.
- `Tools\Update-Libs.ps1` copies PEAK's DLLs into `Libs` again after the game updates.
- `dotnet run --project Tests` runs the tests: arms, walking, weight, hands, and whether every patch still fits PEAK. None of them need the game, but they do need the .NET 10 SDK. Build the mod first for the last one.
- GitHub does all of that for every push, and keeps the finished mod under **Actions** as `PeakVR`.
