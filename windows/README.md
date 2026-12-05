# YouOke for Windows

The YouOke main screen in its own window, with a microphone that Windows plays directly
instead of the browser. That takes a large part of the delay out of the singer's voice. Why it
is built this way: [ADR 0028](../docs/adr/0028-windows-app-for-the-voice.md).

The voice stays on this PC: it is never recorded, saved or sent.

## Run it

You need Windows 10 (2004) or later and the .NET 10 SDK. Windows 11 already has the WebView2
runtime that shows the site; the app says so if it is missing.

From the root of the repository:

```powershell
dotnet build windows/YouOke.slnx -c Release
```

```powershell
./windows/src/YouOke.Desktop/bin/Release/net10.0-windows10.0.19041.0/YouOke.exe
```

Always use a Release build to sing or to measure: Debug code is slower. To show your own copy
of the site instead of the live one, add `--site http://localhost:3000`.

In the app:

- **Microphone** (Ctrl+M) opens the mic's settings. The mic is always off when the app starts.
- **Full screen** is F11, and F11 again to leave.
- The mic in the site's own Settings menu is refused here, and opens the app's mic instead:
  with both on, the voice would be heard twice.
- **The video plays on Windows' default speakers.** The voice plays on the ones you pick.
- Settings are kept in `%LOCALAPPDATA%\YouOke`. Delete that folder to start afresh. It also
  holds the site's cookies, so close any session first.

## Measure the delay

The figure that counts is from the mic to the speakers you sing with, and it includes the TV's
own delay, so it has to be measured in the room.

1. Turn the TV on, unmute it, and set it to the volume you sing at.
2. In the app, open **Microphone**, pick the mic, and pick the TV under **Speakers for the voice**.
3. Turn the mic on. Keep the mic volume low to avoid a squeal.
4. Hold the mic close to the TV's speakers and press **Measure delay**. Six beeps play.
5. "The mic didn't hear the beeps" means the mic was too far away, or the TV was too quiet.

Then do it again with the TV's sound mode changed: **Game mode** on an LG TV, or **Game
Optimizer**, and AI Sound, virtual surround and lip sync turned off. Those are handled inside
the TV, where the app cannot see or shorten them. If the figure stays high, plug speakers into
the PC or the USB box and compare.

For the browser's figure, use **Settings > Microphone > Measure delay** on the site, in Chrome,
with **Low latency** on and the same mic and speakers.

### The command line

`youoke-mic-probe` measures without the app, and shows what the devices can do. It plays beeps
or silence, never the mic.

```powershell
$probe = (Get-ChildItem windows/src/YouOke.Mic.Probe/bin/Release -Recurse -Filter youoke-mic-probe.exe).FullName
```

```powershell
& $probe list
```

```powershell
& $probe measure --in USB --out LG --level 0.5 --runs 3
```

```powershell
& $probe soak --in USB --out LG --seconds 300
```

`--in` and `--out` take part of a device's name. `soak` runs for a while and counts the moments
that would have been heard as clicks. `--in-exclusive` and `--out-exclusive` take the device from every
other app, which is faster, but the video cannot play on the same speakers.

## Test it

```powershell
dotnet test windows/YouOke.slnx
```

## Where things are

| Folder | Holds |
| --- | --- |
| `src/YouOke.Mic.Core` | Everything that can be tested without a sound card: echo, reverb, matching two devices' clocks, reading the beeps, settings, wording |
| `src/YouOke.Mic.Wasapi` | Windows' sound system (WASAPI): devices, streams, and the engine that joins a mic to speakers |
| `src/YouOke.Mic.Probe` | The command line |
| `src/YouOke.Desktop` | The app's window |
| `tests/YouOke.Mic.Core.Tests` | Tests for `YouOke.Mic.Core` |

`VoiceMath` and `VoiceEffects` copy `lib/domain/microphone.ts` and
`lib/client/microphone-graph.ts`, so that the same settings sound the same. Change them together.
