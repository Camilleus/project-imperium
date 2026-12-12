using System;
using System.Collections.Generic;

namespace Imperium.Core.Events;

/// <summary>
/// Typed event bus with deferred, ordered delivery. Events are delivered by <see cref="Flush"/> in global publication order;
/// subscribers of one event type are invoked in subscription order. Events published while flushing are delivered in the same flush.
/// </summary>
public sealed class EventBus
{
    private const int MaxEventsPerFlush = 1_000_000;

    private interface IChannel
    {
        void Dispatch(int index);

        void Clear();
    }

    private sealed class Channel<T> : IChannel
        where T : struct
    {
        public readonly List<T> Events = new();
        public readonly List<Action<T>> Handlers = new();

        public void Dispatch(int index)
        {
            T value = Events[index];
            foreach (Action<T> handler in Handlers) handler(value);
        }

        public void Clear() => Events.Clear();
    }

    private readonly Dictionary<Type, int> _channelIndexByType = new();
    private readonly List<IChannel> _channels = new();
    private readonly List<(int Channel, int Index)> _order = new();
    private bool _flushing;

    public void Subscribe<T>(Action<T> handler)
        where T : struct
    {
        if (_flushing) throw new InvalidOperationException("Subscriptions cannot change during a flush");
        GetChannel<T>(out _).Handlers.Add(handler);
    }

    public void Publish<T>(in T value)
        where T : struct
    {
        Channel<T> channel = GetChannel<T>(out int channelIndex);
        channel.Events.Add(value);
        _order.Add((channelIndex, channel.Events.Count - 1));
    }

    public int Pending => _order.Count;

    public void Flush()
    {
        if (_flushing) throw new InvalidOperationException("Flush is not re-entrant");
        _flushing = true;
        try
        {
            int delivered = 0;
            for (int i = 0; i < _order.Count; i++)
            {
                if (++delivered > MaxEventsPerFlush)
                {
                    throw new InvalidOperationException("Event cascade exceeded the per-flush limit");
                }
                (int channel, int index) = _order[i];
                _channels[channel].Dispatch(index);
            }
        }
        finally
        {
            _order.Clear();
            foreach (IChannel channel in _channels) channel.Clear();
            _flushing = false;
        }
    }

    private Channel<T> GetChannel<T>(out int index)
        where T : struct
    {
        if (!_channelIndexByType.TryGetValue(typeof(T), out index))
        {
            index = _channels.Count;
            _channels.Add(new Channel<T>());
            _channelIndexByType[typeof(T)] = index;
        }
        return (Channel<T>)_channels[index];
    }
}
