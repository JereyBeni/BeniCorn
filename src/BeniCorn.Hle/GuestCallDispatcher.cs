namespace BeniCorn.Hle;

/// <summary>
/// Routes guest trap identifiers to managed HLE handlers. This is not yet an
/// ARM instruction hook: the CPU backend must translate trap instructions into
/// dispatcher calls in a later integration milestone.
/// </summary>
public sealed class GuestCallDispatcher
{
    private readonly Dictionary<uint, Action> _handlers = new();

    public void Register(uint trapAddress, Action handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (!_handlers.TryAdd(trapAddress, handler))
            throw new InvalidOperationException($"A handler is already registered at 0x{trapAddress:X8}.");
    }

    public bool TryDispatch(uint trapAddress)
    {
        if (!_handlers.TryGetValue(trapAddress, out var handler))
            return false;
        handler();
        return true;
    }
}
