/// <summary>When the office is open, and how many minutes a room must stay free between two bookings.</summary>
public record OfficeRules(TimeOnly Opens, TimeOnly Closes, int BreakMinutes);
