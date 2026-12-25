# Performance

Turns frames into decisions: how the game runs, what limits it, which cap it can hold and what to change.

- **Offers:** `FrameStats`, `TargetKeeper`, `WattKeeper` with its `PowerGuard`, `Diagnosis`, `Advisor`, `GameSettings`, and `IAmdDriver` for whoever talks to the driver. For changing a game by talking:
  - `Orders` understands a few phrases, and only when they are all that has been said. Another way to say one of them is a line there and another in its tests, with its opposite and what sounds like it and is not. Something new to ask for is also an `Order`, and `Tuning.Obey` in App has to do something with it.
  - `Proposals` says what can be changed and how it is now, checks what somebody asks for against that and the rules of `Advisor`, and puts it in words for the player. Another option of a game goes in `Option`, in `Names` and in the lists of the schemas, and the tests tell what is missing. `Knobs` and `At` are the same for the player: one step of an option, or all of the quality at a `Level`. `Proposal.For` is a whole `PlayMode`, and `Advisor.For` says what it is made of and in which order. A word that a game has for a level goes in `Word`. Another one of the driver goes in `DriverState`, in the table of `Proposals` and in `Adlx`.
  - `Trial` compares how the game ran before a change and after, minute by minute: it is sure of a difference when it is larger than those from one minute to the next, and until then it says that it may be chance.
- **Knows:** Games.
- **Must not:** call Windows directly, or know about trophies or how a mod gets into a game. What a mod needs of its game comes in the game folder.

## The limit of the driver does not hold every game

The limit is AMD's Frame Rate Target Control, and AMD only offers it [in exclusive full screen](https://www.amd.com/en/products/software/adrenalin/frtc.html), from 30 to 200 FPS, with DirectX 9 to 12 and Vulkan. [ADLX](https://github.com/GPUOpen-LibrariesAndSDKs/ADLX/blob/main/SDK/Include/I3DSettings.h) says "in full-screen applications". Without borders it may work or not.

What was measured apart with PresentMon on a ROG Xbox Ally X, with v0.2.1 and in the menus, agrees:

| Game | Limit | FPS |
|---|---|---|
| Dead Cells, `Composed: Copy with GPU GDI` | 40 | 104–119 |
| Stellar Blade without borders | 30 | 35–46 |
| Stellar Blade in exclusive full screen | 30 | 29–36 |

`Composed: Copy with GPU GDI` is, for [PresentMon](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md), a game in a window. So `GameSession` says two things: that a game ignores the limit, after two windows of frames in a row more than 15 % over it, and, with the `ScreenMode` of each frame, whether it is in a window, which is why. `Independent Flip` does not tell full screen from borderless, so then nothing is said.

The panel needs the opposite: over a game in exclusive full screen it cannot be. So `Advisor` recommends one or the other depending on the game:

- **Without borders**, if the game has a limit of its own that SoraKami can read, or the player wants none.
- **Exclusive full screen**, if in a window it has been seen to ignore the limit and none of its own is known.

**Still to be tried on the handheld:** Dead Cells in exclusive full screen with 40, which should hold, and the same without Lossless Scaling open. Radeon Chill with the same minimum and maximum is another way to limit, but it turns Anti-Lag and Boost off, and players do not agree on whether it works without borders, so it is not used.
