public interface IBookingStore
{
    /// <summary>The bookings of a room on any day, in the order they were made.</summary>
    IReadOnlyList<Booking> ForRoom(string room);

    void Add(Booking booking);
}
