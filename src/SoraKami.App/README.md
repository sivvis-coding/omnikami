# App

The screens, and the only place where modules meet.

- **`IHandheld`** is everything the screens need from the machine. `WindowsHandheld` is the real one; `DemoHandheld` pretends, for tests, screenshots and `--demo`.
- **Two windows, one app:** `MainWindow` has everything; `WidgetWindow` is the panel that comes out over a game, with only what is useful while playing. Both are a `PadWindow`, which is what makes them work with a gamepad. `NoticeWindow` only says for a moment that SoraKami is there, and takes no controls.
- **`Models/`** holds what each screen shows and does, without knowing how it looks. **`Views/`** is how it looks.
- **Everything must work with the gamepad:** D-pad to move, A to press, B to go back, LB/RB to change tab, X to play, Y to talk, right stick to read what does not fit.
- **`ListenModel`** is the player talking, the only one that opens the microphone. There is one for both windows, and it lets go of it, and of the memory it takes, as soon as the player goes away.
- **`AssistantModel`** is the tab where the player talks: always one `Page` with a title, a text, perhaps a list of changes, and up to three buttons, and what goes on decides which. It never listens by itself, and everything stops when the panel goes away. The main button changes by itself, so for a moment it takes no presses: they were for the one before.
- **`Tuning`** is the pages about changing the open game, whoever has had the idea: what to agree on, doing it, taking it back and whether it has helped. A page about how a game was is no longer good when that changes, and its buttons know.
- **`Offer`** is what Claude proposes while it answers. It is checked before a word of it is heard, and in the end it is a page of `Tuning` like any other idea.
- **`NexusModel`** is the catalogue of Nexus Mods, inside the Mods tab, in a game whose folder says what Nexus calls it, and without anti-cheat. It asks nothing until the player goes in. What they choose is downloaded from its page, in the browser, or from here if they have connected a Premium account, and `ModsModel.Fetch` waits for it and installs it.
- **`GameHub.Carry`** makes the changes and remembers how it was. What belongs to the game itself waits on disk until it is closed. While it is open the driver may be changed by somebody else, so what is left of a plan is `GameHub.PlanOf`, not what was saved.
- **`Facts`** and `Proposals.Choices` are all that is said of the machine: `Facts.Now` goes with a report; `Facts.Of`, what can be changed and the ideas already seen, with a question. What is not there is not sent.
- **The look** is that of Windows 11, light or dark as it is, with its letters and icons. What it has of its own is Sora, the cat: the logo, the ring of the frames per second and who listens to you. `Colours.axaml` has every colour twice, named after what it is for; use them with `DynamicResource`, never a colour of your own. Styles are in `App.axaml` and what is drawn by hand in `Views/Drawings.cs`. Nothing faint, no text smaller than 15. The tests measure the contrast.
- **Must not:** contain rules about performance, mods or trophies. Those belong to their modules.
