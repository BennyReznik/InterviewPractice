public record Booking(string Room, DateTime Start, DateTime End);

public enum BookingResult { Accepted, InvalidTime, OutsideHours, Conflict }
