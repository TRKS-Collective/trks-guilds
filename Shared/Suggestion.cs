namespace TrksGuilds.Shared;

/// <summary>One possible word for the chat.</summary>
/// <param name="Value">What is written into the chat.</param>
/// <param name="Hint">Shown next to it.</param>
public sealed record Suggestion(string Value, string Hint = "");
