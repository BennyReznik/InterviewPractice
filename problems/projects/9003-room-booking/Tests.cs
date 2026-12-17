public static class TaskTests
{
    public static BookingResult[] Run(OfficeRules rules, Booking[] requests)
    {
        var service = new BookingService(new Store(), rules);
        return requests.Select(service.TryBook).ToArray();
    }

    class Store : IBookingStore
    {
        readonly List<Booking> all = new();
        public IReadOnlyList<Booking> ForRoom(string room) => all.Where(b => b.Room == room).ToList();
        public void Add(Booking booking) => all.Add(booking);
    }
}
