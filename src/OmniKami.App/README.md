# App

The screens, and the only place where modules meet.

- **`IHandheld`** is everything the screens need from the machine. `WindowsHandheld` is the real one; `DemoHandheld` pretends, for tests, screenshots and `--demo`.
- **Two windows, one app:** `MainWindow` has everything; `WidgetWindow` is the panel that comes out over a game, with only what is useful while playing. Both are a `PadWindow`, which is what makes them work with a gamepad.
- **`Models/`** holds what each screen shows and does, without knowing how it looks. **`Views/`** is how it looks.
- **Everything must work with the gamepad:** D-pad to move, A to press, B to go back, LB/RB to change tab.
- **The look** is Japanese electronics of the eighties on printed paper. Colours live in `Views/Drawings.cs` and styles in `App.axaml`. Always dark ink on light, nothing faint, no text smaller than 16.
- **Must not:** contain rules about performance, mods or trophies. Those belong to their modules.
