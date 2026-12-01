using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim;

namespace MarbleIron.Tests
{
    public static class CalendarTests
    {
        [Test]
        public static void DatesFollowTheProvisionalCalendar()
        {
            var d = GameDate.Start;
            Assert.Equal(1, d.Year); Assert.Equal(1, d.Month); Assert.Equal(1, d.DayOfMonth);
            Assert.That(d.IsMonthStart && d.IsYearStart, "day 0 starts a month and a year");
            d = new GameDate(29);
            Assert.Equal(1, d.Month); Assert.Equal(30, d.DayOfMonth);
            d = d.Next;
            Assert.Equal(2, d.Month); Assert.Equal(1, d.DayOfMonth); Assert.That(d.IsMonthStart, "day 30 starts month 2");
            d = new GameDate(GameDate.DaysPerYear * 3 + 45);
            Assert.Equal(4, d.Year); Assert.Equal(2, d.Month); Assert.Equal(16, d.DayOfMonth);
        }
    }

    public static class SchedulerTests
    {
        [Test]
        public static void TasksRunOnTheirPeriodAndOffset()
        {
            var sim = new Simulation(new World(1));
            var daily = new List<int>(); var monthly = new List<int>(); var yearly = new List<int>(); var every7 = new List<int>();
            sim.Scheduler.Daily("daily", w => daily.Add(w.Date.Day));
            sim.Scheduler.Monthly("monthly", w => monthly.Add(w.Date.Day), dayOfMonth: 5);
            sim.Scheduler.Yearly("yearly", w => yearly.Add(w.Date.Day));
            sim.Scheduler.Every(7, 3, "every7", w => every7.Add(w.Date.Day));
            sim.RunDays(GameDate.DaysPerYear * 2);

            Assert.Equal(720, daily.Count, "daily runs");
            Assert.Equal(24, monthly.Count, "monthly runs");
            Assert.Equal(5, monthly[0], "first monthly run");
            Assert.Equal(35, monthly[1], "second monthly run");
            Assert.Equal(2, yearly.Count, "yearly runs");
            Assert.Equal(360, yearly[1], "second yearly run");
            Assert.Equal(3, every7[0], "offset respected");
            Assert.Equal(10, every7[1], "period respected");
            Assert.Equal(720, sim.World.Date.Day, "date after two years");
            Assert.Equal(720L, sim.World.Revision, "revision counts ticks");
        }

        [Test]
        public static void TasksDueTheSameDayRunInRegistrationOrder()
        {
            var sim = new Simulation(new World(1));
            var order = new List<string>();
            sim.Scheduler.Monthly("b", w => order.Add("b"));
            sim.Scheduler.Daily("a", w => order.Add("a"));
            sim.Scheduler.Yearly("c", w => order.Add("c"));
            sim.Tick();
            Assert.Equal("b,a,c", string.Join(",", order));
        }

        [Test]
        public static void SchedulerRejectsBadTasks()
        {
            var s = new Scheduler();
            s.Daily("x", w => { });
            Assert.That(Throws(() => s.Daily("x", w => { })), "duplicate name");
            Assert.That(Throws(() => s.Every(0, 0, "y", w => { })), "zero period");
            Assert.That(Throws(() => s.Every(5, 5, "z", w => { })), "offset must be below period");
        }

        internal static bool Throws(Action a)
        {
            try { a(); return false; } catch (ArgumentException) { return true; }
        }
    }

    public static class CommandTests
    {
        /// <summary>Test command: adds to a shared counter, rejected when told to be.</summary>
        private sealed class AddCommand : ICommand
        {
            public readonly int[] Counter; public readonly int Amount; public bool Allowed = true;
            public AddCommand(int[] counter, int amount) { Counter = counter; Amount = amount; }
            public CommandResult Validate(World world) => Allowed ? CommandResult.Ok : CommandResult.Reject("not allowed today");
            public void Apply(World world) => Counter[0] += Amount;
        }

        [Test]
        public static void CommandsApplyAtTheNextTickBoundaryInOrder()
        {
            var sim = new Simulation(new World(1));
            var counter = new int[1];
            var seen = new List<int>();
            sim.Scheduler.Daily("observe", w => seen.Add(counter[0]));
            sim.RunDays(3);
            Assert.That(sim.Submit(new AddCommand(counter, 5)).Accepted, "accepted on submit");
            Assert.That(sim.Submit(new AddCommand(counter, 2)).Accepted, "accepted on submit");
            Assert.Equal(0, counter[0], "nothing changes before the tick");
            Assert.Equal(2, sim.PendingCount);
            sim.Tick();
            Assert.Equal(7, counter[0], "both applied");
            Assert.Equal(7, seen[3], "the day's tasks see the applied commands");
            Assert.Equal(2, sim.History.Count);
            Assert.Equal(3, sim.History[0].Day, "resolved on day 3");
            Assert.Equal(5, ((AddCommand)sim.History[0].Command).Amount, "submission order kept");
        }

        [Test]
        public static void CommandsAreRevalidatedAtTheBoundary()
        {
            var sim = new Simulation(new World(1));
            var counter = new int[1];
            var refused = new AddCommand(counter, 1) { Allowed = false };
            var r = sim.Submit(refused);
            Assert.That(!r.Accepted && r.Reason == "not allowed today", "rejected on submit with a reason");
            Assert.Equal(0, sim.PendingCount, "rejected commands are not queued");

            var changesMind = new AddCommand(counter, 1);
            sim.Submit(changesMind);
            changesMind.Allowed = false; // the world changed before the tick
            CommandRecord resolved = null;
            sim.CommandResolved += rec => resolved = rec;
            sim.Tick();
            Assert.Equal(0, counter[0], "not applied");
            Assert.That(resolved != null && !resolved.Result.Accepted, "recorded as rejected");
        }
    }

    public static class ClockTests
    {
        [Test]
        public static void ClockConvertsRealTimeToTicks()
        {
            var c = new SimClock();
            int total = 0;
            for (int i = 0; i < 60; i++) total += c.Advance(1.0 / 60); // one second at Normal
            Assert.Equal(2, total, "normal speed: 2 days per second");

            c.Speed = GameSpeed.Fastest;
            total = 0;
            for (int i = 0; i < 60; i++) total += c.Advance(1.0 / 60);
            Assert.That(total >= 19 && total <= 20, "fastest: about 20 days per second, got " + total);

            c.Speed = GameSpeed.Paused;
            Assert.Equal(0, c.Advance(10), "paused");
        }

        [Test]
        public static void ClockCapsWorkPerFrameAndDropsLongBacklogs()
        {
            var c = new SimClock { Speed = GameSpeed.Fastest };
            Assert.Equal(SimClock.MaxTicksPerFrame, c.Advance(5.0), "a long frame runs at most the cap");
            int rest = 0;
            for (int i = 0; i < 100; i++) rest += c.Advance(0);
            Assert.That(rest <= 20, "at most one second of backlog survives, got " + rest);
            Assert.Equal(0, c.Advance(-1), "negative time ignored");
        }
    }

    public static class EmptyWorldTests
    {
        /// <summary>Work package 1.0 "done when": an empty world ticks.</summary>
        [Test]
        public static void EmptyWorldTicksFiftyYears()
        {
            var sim = new Simulation(new World(123));
            int newYears = 0;
            sim.Scheduler.Yearly("new year", w => newYears++);
            sim.RunDays(GameDate.DaysPerYear * 50);
            Assert.Equal(50, newYears);
            Assert.Equal(51, sim.World.Date.Year);
        }
    }
}
