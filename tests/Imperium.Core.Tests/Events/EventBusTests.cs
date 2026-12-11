using System;
using System.Collections.Generic;
using Imperium.Core.Events;

namespace Imperium.Core.Tests.Events;

public class EventBusTests
{
    private struct A { public int V; }

    private struct B { public int V; }

    [Fact]
    public void Publish_IsDeferredUntilFlush()
    {
        var bus = new EventBus();
        int received = 0;
        bus.Subscribe<A>(_ => received++);
        bus.Publish(new A());
        Assert.Equal(0, received);
        Assert.Equal(1, bus.Pending);
        bus.Flush();
        Assert.Equal(1, received);
        Assert.Equal(0, bus.Pending);
    }

    [Fact]
    public void Flush_DeliversInGlobalPublicationOrder_AcrossTypes()
    {
        var bus = new EventBus();
        var log = new List<string>();
        bus.Subscribe<A>(e => log.Add($"A{e.V}"));
        bus.Subscribe<B>(e => log.Add($"B{e.V}"));
        bus.Publish(new B { V = 1 });
        bus.Publish(new A { V = 2 });
        bus.Publish(new B { V = 3 });
        bus.Publish(new A { V = 4 });
        bus.Flush();
        Assert.Equal(new[] { "B1", "A2", "B3", "A4" }, log);
    }

    [Fact]
    public void Subscribers_AreInvokedInSubscriptionOrder()
    {
        var bus = new EventBus();
        var log = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            int id = i;
            bus.Subscribe<A>(_ => log.Add(id));
        }
        bus.Publish(new A());
        bus.Flush();
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, log);
    }

    [Fact]
    public void SubscriptionOrder_AcrossTypes_DoesNotAffectDeliveryOrder()
    {
        var log1 = new List<string>();
        var bus1 = new EventBus();
        bus1.Subscribe<A>(e => log1.Add("A"));
        bus1.Subscribe<B>(e => log1.Add("B"));
        var log2 = new List<string>();
        var bus2 = new EventBus();
        bus2.Subscribe<B>(e => log2.Add("B"));
        bus2.Subscribe<A>(e => log2.Add("A"));
        foreach (EventBus bus in new[] { bus1, bus2 })
        {
            bus.Publish(new A());
            bus.Publish(new B());
            bus.Publish(new A());
            bus.Flush();
        }
        Assert.Equal(log1, log2);
        Assert.Equal(new[] { "A", "B", "A" }, log1);
    }

    [Fact]
    public void EventsPublishedWhileFlushing_AreDeliveredInTheSameFlush_AfterQueuedOnes()
    {
        var bus = new EventBus();
        var log = new List<string>();
        bus.Subscribe<A>(e =>
        {
            log.Add($"A{e.V}");
            if (e.V == 1) bus.Publish(new B { V = 10 });
        });
        bus.Subscribe<B>(e => log.Add($"B{e.V}"));
        bus.Publish(new A { V = 1 });
        bus.Publish(new A { V = 2 });
        bus.Flush();
        Assert.Equal(new[] { "A1", "A2", "B10" }, log);
        Assert.Equal(0, bus.Pending);
    }

    [Fact]
    public void Flush_WithoutSubscribersOrEvents_IsHarmless_AndEventsAreDiscarded()
    {
        var bus = new EventBus();
        bus.Flush();
        bus.Publish(new A());
        bus.Flush();
        int received = 0;
        bus.Subscribe<A>(_ => received++);
        bus.Flush();
        Assert.Equal(0, received);
    }

    [Fact]
    public void EventValue_IsCapturedAtPublishTime()
    {
        var bus = new EventBus();
        int seen = 0;
        bus.Subscribe<A>(e => seen = e.V);
        var value = new A { V = 1 };
        bus.Publish(value);
        value.V = 2;
        bus.Flush();
        Assert.Equal(1, seen);
    }

    [Fact]
    public void Subscribe_DuringFlush_Throws()
    {
        var bus = new EventBus();
        Exception? caught = null;
        bus.Subscribe<A>(_ =>
        {
            try { bus.Subscribe<A>(_ => { }); }
            catch (InvalidOperationException ex) { caught = ex; }
        });
        bus.Publish(new A());
        bus.Flush();
        Assert.NotNull(caught);
    }

    [Fact]
    public void Flush_IsNotReentrant()
    {
        var bus = new EventBus();
        bus.Subscribe<A>(_ => bus.Flush());
        bus.Publish(new A());
        Assert.Throws<InvalidOperationException>(() => bus.Flush());
    }

    [Fact]
    public void RunawayCascade_IsStoppedByPerFlushLimit_AndBusRemainsUsable()
    {
        var bus = new EventBus();
        int delivered = 0;
        bus.Subscribe<A>(e =>
        {
            delivered++;
            bus.Publish(new A());
        });
        bus.Publish(new A());
        Assert.Throws<InvalidOperationException>(() => bus.Flush());
        Assert.Equal(1_000_000, delivered);
        Assert.Equal(0, bus.Pending);

        var fresh = new List<int>();
        bus.Subscribe<B>(e => fresh.Add(e.V));
        bus.Publish(new B { V = 1 });
        bus.Flush();
        Assert.Equal(new[] { 1 }, fresh);
    }

    /// <summary>
    /// Pinned behavior: a throwing handler propagates (not swallowed) but all not-yet-delivered events are dropped by the flush cleanup.
    /// Whether that is acceptable is a design decision (error recovery policy), not changed here.
    /// </summary>
    [Fact]
    public void HandlerException_Propagates_AndDropsUndeliveredEvents_CurrentBehavior()
    {
        var bus = new EventBus();
        var log = new List<int>();
        bus.Subscribe<A>(e =>
        {
            if (e.V == 2) throw new InvalidOperationException("boom");
            log.Add(e.V);
        });
        bus.Publish(new A { V = 1 });
        bus.Publish(new A { V = 2 });
        bus.Publish(new A { V = 3 });
        Assert.Throws<InvalidOperationException>(() => bus.Flush());
        Assert.Equal(new[] { 1 }, log);
        Assert.Equal(0, bus.Pending);
        bus.Flush();
        Assert.Equal(new[] { 1 }, log);
    }

    /// <summary>Pinned: a null handler is accepted at Subscribe and only fails at delivery time.</summary>
    [Fact]
    public void NullHandler_IsAcceptedAtSubscribe_AndFailsAtFlush_CurrentBehavior()
    {
        var bus = new EventBus();
        bus.Subscribe<A>(null!);
        bus.Publish(new A());
        Assert.Throws<NullReferenceException>(() => bus.Flush());
    }

    [Fact]
    public void SameScenario_ProducesIdenticalDeliveryTrace()
    {
        static List<string> Run()
        {
            var bus = new EventBus();
            var log = new List<string>();
            bus.Subscribe<A>(e =>
            {
                log.Add($"A{e.V}");
                if (e.V < 20) bus.Publish(new B { V = e.V + 1 });
            });
            bus.Subscribe<B>(e =>
            {
                log.Add($"B{e.V}");
                if (e.V < 20) bus.Publish(new A { V = e.V + 1 });
            });
            for (int i = 0; i < 5; i++)
            {
                bus.Publish(new A { V = i });
                bus.Publish(new B { V = i });
            }
            bus.Flush();
            return log;
        }
        Assert.Equal(Run(), Run());
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Size = 64)]
    private struct Fat
    {
        public long A;
    }

    /// <summary>Delivered events must not be retained: memory after many publish/flush cycles stays bounded.</summary>
    [Fact]
    public void DeliveredEvents_AreNotRetained_AcrossManyFlushes()
    {
        var bus = new EventBus();
        long delivered = 0;
        bus.Subscribe<Fat>(_ => delivered++);

        static void Cycle(EventBus b)
        {
            for (int i = 0; i < 10_000; i++) b.Publish(new Fat { A = i });
            b.Flush();
        }

        Cycle(bus);
        Cycle(bus);
        long baseline = GC.GetTotalMemory(forceFullCollection: true);
        for (int i = 0; i < 100; i++) Cycle(bus);
        long after = GC.GetTotalMemory(forceFullCollection: true);

        Assert.Equal(1_020_000, delivered);
        Assert.True(after - baseline < 8_000_000, $"memory grew by {after - baseline} bytes (a retained 1M-event backlog would be 64 MB)");
    }
}
