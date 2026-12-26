using System;
using System.Globalization;

namespace Goodnight
{
    // One time sample per UI action. Elapsed timers are immune to wall clock adjustments.
    internal struct Moment
    {
        public readonly DateTime Utc;
        public readonly long TicksMs;
        public Moment(DateTime utc, long milliseconds)
        {
            Utc = utc;
            TicksMs = milliseconds;
        }

        public DateTime Local { get { return Utc.ToLocalTime(); } }
    }

    internal static class Schedule
    {
        public static bool Number(string text, int min, int max, out int n)
        {
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n)
                && n >= min && n <= max;
        }

        // Find the next real occurrence of a local clock time, including both sides of a DST fold.
        public static bool Next(DateTime utc, TimeZoneInfo zone, int hour, int minute, out DateTime target)
        {
            target = DateTime.MaxValue;
            if (hour < 0 || hour > 23 || minute < 0 || minute > 59) return false;
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
            DateTime at = DateTime.SpecifyKind(local.Date, DateTimeKind.Unspecified).AddHours(hour).AddMinutes(minute);
            for (int day = 0; day <= 2; day++, at = at.AddDays(1))
            {
                if (zone.IsInvalidTime(at)) continue; // A spring transition can skip the whole selected minute.
                TimeSpan[] offsets = zone.IsAmbiguousTime(at)
                    ? zone.GetAmbiguousTimeOffsets(at) : new[] { zone.GetUtcOffset(at) };
                foreach (TimeSpan offset in offsets)
                {
                    DateTime candidate = new DateTimeOffset(at, offset).UtcDateTime;
                    if (candidate > utc && candidate < target) target = candidate;
                }
                if (target != DateTime.MaxValue) return true;
            }
            return false;
        }

        public static string Clock(long ms)
        {
            long s = Math.Max(0, ms + 999) / 1000;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", s / 3600, s / 60 % 60, s % 60);
        }

        public static string At(DateTime local, DateTime targetLocal, bool seconds)
        {
            int days = (targetLocal.Date - local.Date).Days;
            string day = days == 0 ? "今天" : days == 1 ? "明天" : targetLocal.ToString("M 月 d 日");
            return day + " " + targetLocal.ToString(seconds ? "HH:mm:ss" : "HH:mm", CultureInfo.InvariantCulture);
        }
    }

    internal enum Step { Waiting, Warn, Missed, Due }

    internal sealed class TimerPlan
    {
        public const long Max = 99L * 3600000;
        long endTick, frozen, lastTick, lastRemaining;
        DateTime? fixedUtc;
        bool warned;
        public bool Active { get; private set; }
        public bool Paused { get; private set; }
        public bool RemindOnly { get; private set; }
        public long TotalMs { get; private set; }

        public void Start(Moment now, long durationMs, DateTime? absoluteUtc, bool remindOnly)
        {
            if (Active) throw new InvalidOperationException();
            if (absoluteUtc.HasValue) durationMs = (long)Math.Ceiling((absoluteUtc.Value - now.Utc).TotalMilliseconds);
            if (durationMs <= 0 || durationMs > Max) throw new ArgumentOutOfRangeException("durationMs");
            Active = true;
            RemindOnly = remindOnly;
            Paused = warned = false;
            TotalMs = lastRemaining = durationMs;
            lastTick = now.TicksMs;
            endTick = now.TicksMs + durationMs;
            fixedUtc = absoluteUtc;
        }

        public long Left(Moment now)
        {
            if (!Active) return 0;
            if (Paused) return frozen;
            return fixedUtc.HasValue ? (long)Math.Ceiling((fixedUtc.Value - now.Utc).TotalMilliseconds)
                                     : endTick - now.TicksMs;
        }

        public void Cancel() { Active = Paused = false; }

        public bool TogglePause(Moment now)
        {
            if (!Active || Left(now) <= 0) return false;
            if (!Paused)
            {
                frozen = Left(now);
                Paused = true;
            }
            else
            {
                Paused = false;
                fixedUtc = null; // A pause always keeps the remaining duration.
                lastTick = now.TicksMs;
                lastRemaining = frozen;
                endTick = now.TicksMs + frozen;
            }
            return true;
        }

        public bool Extend(Moment now, int minutes)
        {
            long add = minutes * 60000L;
            if (!Active || minutes < 1 || Left(now) <= 0 || TotalMs + add > Max) return false;
            if (Paused) frozen += add;
            else if (fixedUtc.HasValue) fixedUtc = fixedUtc.Value.AddMilliseconds(add);
            else endTick += add;
            TotalMs += add;
            lastRemaining = Left(now);
            warned = false;
            return true;
        }

        public Step Advance(Moment now, bool warning)
        {
            if (!Active || Paused) return Step.Waiting;
            long ms = Left(now);
            long gap = now.TicksMs - lastTick;
            bool jump = Math.Abs(ms - lastRemaining + gap) > 3000;
            lastTick = now.TicksMs;
            lastRemaining = ms;
            // Fail closed when waking up, a blocked dispatcher or a clock jump skips the deadline.
            if (ms <= 0)
            {
                Cancel();
                return gap > 3500 || ms < -3000 || jump ? Step.Missed : Step.Due;
            }
            if (ms > 60000) warned = false;
            if (!warned && warning && !RemindOnly && ms <= 60000)
            {
                warned = true;
                return Step.Warn;
            }
            return Step.Waiting;
        }
    }
}
