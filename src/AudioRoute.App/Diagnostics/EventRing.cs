using AudioRoute.App.Models;

namespace AudioRoute.App.Diagnostics;

public sealed class EventRing
{
    private readonly object _gate = new();
    private readonly LinkedList<RouteEventItem> _items = new();
    private readonly int _capacity;

    public EventRing(int capacity = 50)
    {
        _capacity = Math.Max(1, capacity);
    }

    public void Add(string category, string level, string message)
    {
        lock (_gate)
        {
            _items.AddLast(new RouteEventItem
            {
                Timestamp = DateTime.Now,
                Category = category,
                Level = level,
                Message = message
            });
            while (_items.Count > _capacity) _items.RemoveFirst();
        }
    }

    public IReadOnlyList<RouteEventItem> Snapshot()
    {
        lock (_gate)
        {
            return _items.Reverse().ToList();
        }
    }

    public void Clear()
    {
        lock (_gate) _items.Clear();
    }
}
