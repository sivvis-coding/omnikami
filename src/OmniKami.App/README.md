# App

The screens, and the only place where modules meet.

- **`IHandheld`** is everything the screens need from the machine. `WindowsHandheld` is the real one; `DemoHandheld` pretends, for tests, screenshots and `--demo`.
- **`Models/`** holds what each screen shows and does, without knowing how it looks. **`Views/`** is how it looks.
- **Everything must work with the gamepad:** D-pad to move, A to press, B to go back, LB/RB to change tab.
- **Must not:** contain rules about performance, mods or trophies. Those belong to their modules.
