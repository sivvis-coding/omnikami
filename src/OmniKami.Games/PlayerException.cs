namespace OmniKami.Games;

/// <summary>Something went wrong and the message, in Spanish, is ready for the player.</summary>
public class PlayerException(string message) : Exception(message);
