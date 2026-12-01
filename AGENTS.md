# AGENTS.md

Goal: write a Unity `EditorWindow` that `com.hebtcd.editor-simulator` can drive.

## Do this

1. Copy `Samples~/DrivableWindow/` and adapt it.
2. Use UI Toolkit for interactive UI.
3. Give every interactive element a stable, unique `name`.
4. Keep the sample's `EditorSimulatorSession` / `FileChannel` wiring.
5. Make the smoke test pass: find by name, click, observe the effect, verify one disabled refusal, then release.

## Done means

The smoke test is green. Everything else in this repository is reference implementation detail unless you are changing the simulator itself.

For command-line Unity runs, use `-batchmode` without `-nographics`; editor windows cannot be created with `-nographics`.
