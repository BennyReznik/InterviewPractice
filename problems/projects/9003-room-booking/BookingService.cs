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
        throw new NotImplementedException();
    }
}
