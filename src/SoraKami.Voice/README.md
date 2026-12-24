# Voice

Turns what the player says into text, and text into a voice, without leaving the machine.

- **Offers, to hear:** `Listener`, which opens the microphone and closes it when they stop talking; `Ear`, which understands the words; and `SpeechModel`, the 340 MB file it needs, downloaded once if the player agrees.
- **Offers, to talk:** `Talker`, which reads aloud a text that is still being written; `Sentences`, which cuts it; `WindowsMouth`, the voices in Spanish that Windows has; and `Speaker`, which asks Windows to turn the game down meanwhile. A better voice only has to be an `IMouth`.
- **Knows:** Games.
- **Must not:** open the microphone unless the player has just asked for it, keep or send what it hears, or use the graphics card, which belongs to the game.
