/// <summary>Tool: what a tool returned, after the assistant asked for it.</summary>
public enum Role { System, User, Assistant, Tool }

public record Message(Role Role, string Text);
