public class BookingService
{
    private readonly IBookingStore _store;
    private readonly OfficeRules _rules;

    public BookingService(IBookingStore store, OfficeRules rules)
    {
        _store = store;
        _rules = rules;
    }

    /// <summary>Saves the booking if the room is free, and says what happened.</summary>
    public BookingResult TryBook(Booking request)
    {
        if (request.End <= request.Start) return BookingResult.InvalidTime;
        if (!IsWithinHours(request)) return BookingResult.OutsideHours;
        if (_store.ForRoom(request.Room).Any(b => IsTooClose(b, request))) return BookingResult.Conflict;

        _store.Add(request);
        return BookingResult.Accepted;
    }

    private bool IsWithinHours(Booking b) =>
        b.Start.Date == b.End.Date
        && TimeOnly.FromDateTime(b.Start) >= _rules.Opens
        && TimeOnly.FromDateTime(b.End) <= _rules.Closes;

    private bool IsTooClose(Booking existing, Booking request) =>
        request.Start < existing.End.AddMinutes(_rules.BreakMinutes)
        && existing.Start.AddMinutes(-_rules.BreakMinutes) < request.End;
}
