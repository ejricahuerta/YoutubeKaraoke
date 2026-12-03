# 0028. A Windows app plays the voice with less delay than a browser

- Status: Accepted
- Date: 2026-12-02

## Context
The main screen's microphone ([0024](0024-main-screen-microphone.md)) plays the singer's voice
through Web Audio. Its delay was measured at about 85-95 ms on a Windows laptop, with Low latency
on, and singers notice from about 50 ms. A page cannot do better: it does not choose the buffers
that the browser and Windows put between the mic and the speakers.

The host sings through a USB mic box (no maker's ASIO driver) into a Windows PC, with the
sound and the picture on an LG TV over HDMI, and asked for a full desktop version of YouOke, not
only a tool beside the browser.

## Decision
- **A Windows app** in `windows/`, in C# on .NET 10 with WPF. Its window shows the live site in
  WebView2. A panel beside it holds the microphone, with the site's echo and reverb settings.
- **The voice does not go through the page.** The app opens the mic and the speakers through
  WASAPI and does the echo and reverb itself, with the sums of `lib/domain/microphone.ts`. When
  the page asks for the mic, the app refuses and opens its own panel, or the voice would play
  twice.
- **Shared mode, with the shortest period each device allows**, and Windows' own sound effects
  bypassed (raw streams). On the test PC that is 2 ms for the USB box and the built-in sound, and
  10 ms for the TV.
- **With long periods the block is handed over late**, 4 ms before Windows collects it rather
  than as soon as it can be, so the voice in it is newer.
- **Two devices, two clocks**: the voice is played slightly faster or slower (too little to
  hear) to keep just enough of it waiting.
- **No echo cancellation or noise suppression.** They cost delay. The panel says what to do
  about a squeal.
- **The mic is always off when the app starts.** Everything else is kept, in
  `%LOCALAPPDATA%\YouOke`.
- **The voice is never recorded, saved or sent**, and the app has no telemetry of its own.
- **Measure delay** plays the same six 1500 Hz beeps as the site, but looks for that pitch across
  all of them instead of the first loud sample, and says so when it did not hear them.

## Why
Delay from mic to speakers, measured with the same beeps on the PC's built-in mic and speakers:

| Path | Delay |
| --- | --- |
| Chrome, the site's steps with Low latency on (3 runs) | 89, 93, 96 ms |
| This app, shared mode, 2 ms periods | 29-30 ms |
| Shared mode with a 10 ms output period, as the TV has, handed over early | 51-52 ms |
| The same, handed over late (what the app does) | 43 ms |
| Exclusive mode, both ways | 20 ms |

- **Exclusive mode lost**, though it is faster: it takes the device from every other app, so the
  video could not play on the TV that the voice plays on.
- **WebView2 over Electron or Tauri**: it is part of Windows 11, and the same program can hold
  the sound code. Rust was not on the PC; the .NET SDK was.
- **C# over C++**: the audio threads allocate nothing and run at Windows' "Pro Audio" priority,
  and no block was late in a 5-minute run. C++ would have been more code for little or no
  less delay.
- **An ASIO driver** (ASIO4ALL, say) would be one more thing to install, and takes the device to
  itself like exclusive mode.
- **The site is shown as it is**, so the app needs no release when the site changes.

## Consequences
- **The delay on the LG TV itself is not measured.** The TV was not making a sound when this was
  built. 43 ms is for the same buffers on other speakers; the TV's own sound processing comes on
  top, and no program can shorten it. `windows/README.md` says how to measure it.
- The path from the USB box to the TV ran for 5 minutes, playing silence, with no clicks: no
  block was late, the mic never ran out, and the slowest block took 0.3 ms to prepare. The app
  and Windows held 8.7 ms of sound between them. Echo and reverb were not part of that run.
- The sound is written twice, in TypeScript and in C#. A change to it belongs in both.
- The app does not have the site's **Effects only** switch
  ([0024](0024-main-screen-microphone.md)), which was added while the app was being built.
- Feedback is likelier than in the browser, because nothing cancels it.
- The app is not signed and has no installer: it is built and run from the repository. It needs
  the .NET 10 SDK, or the runtime for a copy built elsewhere.
- CI does not build or test it.
- The site's Settings menu still has a Microphone row, which in the app leads to a refusal and
  the app's own panel.

## Revisit when
- The delay measured on the TV is over about 50 ms with the TV in its game mode. Then: exclusive
  mode with the video's sound captured and mixed in by the app, or separate speakers for the voice.
- WASAPI shared mode gives the TV's driver shorter periods than 10 ms.
- Hosts on other PCs want it: then it needs an installer, a signature and CI.
- Two singers want a mic each.
