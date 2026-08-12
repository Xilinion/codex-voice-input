# Changelog

## Unreleased

### Fixed

- Keep the capsule on a live display. It is a tool window, which the shell does not
  relocate when a monitor goes away, so closing a laptop lid or unplugging a dock left it
  stranded at coordinates belonging to no display: recording and pasting kept working
  while the capsule was nowhere to be seen. It now reacts to display, work-area and
  resume-from-sleep notifications, and a watchdog re-anchors it and restores its
  always-on-top position for the cases no single notification covers.
- Let the docked capsule be pulled back off the screen edge. Dragging it inwards used to
  be ignored outright — only its vertical position could change — so the full capsule
  could not be recovered by the one gesture that suggests itself.
- Stop mistaking clicks for drags on the docked capsule. The drag threshold was measured
  in physical pixels, so on a 150%/200% display a couple of pixels of hand tremor turned
  a click into a drag and the capsule refused to expand.
- Contain exceptions inside the capsule's window procedure instead of letting them unwind
  into native code, and stop clamping a window position against an inverted range when the
  capsule is larger than the work area it is fitted into.
- Wait for the hotkey's modifier keys to be released before injecting text, so the
  recognition is no longer swallowed by the target application as Ctrl/Alt shortcuts.
- Pin the capsule's layered bitmap to 96 DPI so point-sized fonts are not scaled by both
  the monitor DPI and the render transform; the recording timer no longer loses its
  seconds on 125%/150% displays.
- Read the capsule's DPI from its own monitor instead of only the primary display.
- Size the settings window in physical pixels, so it is no longer shrunk to 1/scale of
  the space its content needs on a scaled display.

### Changed

- The default shortcut is now the two-key `Ctrl+Win` chord instead of `Ctrl+Alt+Space`.
  Configurations still on the old default are migrated once on start; a shortcut you
  picked yourself is left alone.

### Added

- Modifier-only shortcuts such as `Ctrl+Win`, detected with a low-level keyboard hook
  because `RegisterHotKey` always requires an ordinary trigger key. They fire on release
  and stand aside when another key joins the chord, so `Ctrl+Win+←` and friends still
  reach Windows, and the Start menu no longer opens for Win-based chords.
- Copy every finished recognition to the clipboard automatically (configurable).
- Choose between clipboard paste (default) and character-by-character typing.
- Adjustable capsule size from 75% to 250% on top of the monitor DPI scale.
- A resizable settings window that remembers its size.
- Send newlines and tabs as real Return/Tab keys when typing text.

## 0.1.2 - 2026-07-14

### Fixed

- Prevent clipboard contention or WinRT clipboard failures from terminating the application.
- Replace direct WinRT clipboard writes with a retried Win32 Unicode clipboard service.
- Preserve literal words such as `空格`, `逗号`, and `句号` instead of replacing them globally.
- Reject shortcuts containing multiple ordinary keys and suppress key-repeat hotkey events.
- Map Codex authentication, throttling, and other HTTP failures from status codes.
- Delete stale temporary WAV files at startup and cap the diagnostic log at 5 MB.

### Added

- Add a self-contained one-click Windows installer with desktop and Start menu shortcuts.
- Bundle the .NET 8 runtime in both installer and portable distributions.
- Enforce a lightweight named-mutex single instance.

### Removed

- Remove the unused native and TSF placeholder projects.

## 0.1.1 - 2026-07-14

### Added

- Original Codex Voice Input application icon and consistent product naming.
- Public Windows CI and tag-driven GitHub Release automation.
- SHA-256 checksums and a PowerShell installer for release assets.
- Chinese and English project documentation, security policy, contribution guide, and issue templates.

### Changed

- Extracted the application from the Claudio monorepo into a standalone repository.
- Made build scripts independent from private workspace paths and local NuGet configuration.

## 0.1.0 - 2026-07-14

Initial public Windows release.

### Added

- Floating WinUI 3 voice-input capsule with edge docking.
- Live microphone waveform, Codex transcription, preview, copy, history, and text injection.
- Runtime hotkey and microphone switching.
- Automatic temporary recording cleanup.
