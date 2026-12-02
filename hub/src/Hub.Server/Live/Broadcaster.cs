using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Hub.Server.Live;

/// <summary>
/// Fans items out to live subscribers (the dashboard's event streams). Each subscriber gets a
/// snapshot first, then every published item. A slow subscriber drops its oldest items rather than
/// holding anyone else up.
/// </summary>
public sealed class Broadcaster<T>
{
    private readonly ConcurrentDictionary<Channel<T>, byte> _subscribers = new();

    public void Publish(T item)
    {
        foreach (var subscriber in _subscribers.Keys) subscriber.Writer.TryWrite(item);
    }

    public async IAsyncEnumerable<T> SubscribeAsync(Func<IEnumerable<T>> snapshot, [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var channel = Channel.CreateBounded<T>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
        _subscribers[channel] = 0;   // subscribe before the snapshot, so nothing falls between them
        try
        {
            foreach (var item in snapshot()) yield return item;
            await foreach (var item in channel.Reader.ReadAllAsync(ct)) yield return item;
        }
        finally
        {
            _subscribers.TryRemove(channel, out _);
        }
    }
}
