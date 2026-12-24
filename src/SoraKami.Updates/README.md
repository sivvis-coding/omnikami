# Updates

Knows when there is a newer SoraKami, and puts it where this one is when the player says so.

- **Offers:** `Updater`. `Look` asks GitHub for the versions of this repository, and sends nothing about the player or the machine. `Prepare` downloads one, checks its SHA-256 with the one that GitHub gives, checks that it starts on this machine, and leaves it beside the program. The app then ends and the new one takes its place, with `Replace`: never while the old one is open, because it still reads parts of its own file. The old one is kept until the new one has been open for a minute (`Tidy`).
- **Knows:** Games.
- **Must not:** download or change anything before the player presses the button, or take a file from any other place. The SHA-256 says that the file has arrived whole, not who made it: for that there is only GitHub's word.
