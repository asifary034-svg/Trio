using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace SlotDesk
{
    // One account, one tracked terminal. All totals are integer percentage points.
    public sealed class Allowance
    {
        public sealed class Cycle
        {
            public long ResetsAt { get; set; }
            public int HighWater { get; set; }
            public bool Seeded { get; set; }
            public Dictionary<string, int> ByProject { get; set; }

            public Cycle() { ByProject = new Dictionary<string, int>(); }
        }

        public Dictionary<string, Cycle> Windows { get; set; }
        public string ActiveProject { get; set; }

        public Allowance() { Windows = new Dictionary<string, Cycle>(); }

        [ScriptIgnore]
        public bool Tracking { get { return !string.IsNullOrWhiteSpace(ActiveProject); } }

        // The UI supplies absolute Windows paths. Canonical keys remain case-insensitive
        // even when JavaScriptSerializer recreates a dictionary with its default comparer.
        static string Key(string project)
        {
            return string.IsNullOrWhiteSpace(project) ? null :
                project.Replace('/', '\\').TrimEnd('\\').ToUpperInvariant();
        }

        static bool Identified(Period p)
        {
            return p != null && p.Reset.HasValue && !string.IsNullOrWhiteSpace(p.Label);
        }

        static long Reset(Period p)
        {
            return new DateTimeOffset(p.Reset.Value).ToUnixTimeSeconds();
        }

        internal void Begin(string project, Account before)
        {
            Stop();
            ActiveProject = Key(project);
            Update(before, false);
        }

        internal void Stop()
        {
            ActiveProject = null;
            if (Windows != null)
                foreach (Cycle window in Windows.Values)
                    if (window != null) window.Seeded = false;
        }

        internal void Update(Account now, bool finish)
        {
            if (Windows == null) Windows = new Dictionary<string, Cycle>();
            if (now != null)
            {
                Observe(now.First);
                Observe(now.Second);
            }
            if (finish) Stop();
        }

        void Observe(Period p)
        {
            if (!Identified(p) || p.Remaining < 0 || p.Remaining > 100) return;
            long reset = Reset(p);
            Cycle window;
            if (!Windows.TryGetValue(p.Label, out window) || window == null || window.ResetsAt < reset)
            {
                window = new Cycle { ResetsAt = reset };
                Windows[p.Label] = window;
            }
            // A delayed response from an earlier period must not undo a reset.
            if (window.ResetsAt != reset) return;
            int used = 100 - p.Remaining;
            if (Tracking && window.Seeded && used > window.HighWater)
            {
                if (window.ByProject == null) window.ByProject = new Dictionary<string, int>();
                int previous = Used(ActiveProject, p);
                window.ByProject[Key(ActiveProject)] = Math.Min(100, previous + used - window.HighWater);
            }
            // Retain the highest observation even between runs. A transient downward
            // correction followed by recovery must not charge the same points twice.
            window.HighWater = Math.Max(window.HighWater, used);
            window.Seeded = Tracking;
        }

        internal int Used(string project, Period p)
        {
            string key = Key(project);
            Cycle window;
            int value;
            if (string.IsNullOrEmpty(key) || !Identified(p) || Windows == null ||
                !Windows.TryGetValue(p.Label, out window) || window == null || window.ResetsAt != Reset(p) ||
                window.ByProject == null || !window.ByProject.TryGetValue(key, out value)) return 0;
            return Math.Max(0, Math.Min(100, value));
        }

        internal int Left(string project, int percent, Period p)
        {
            if (p == null || p.Remaining <= 0 || percent <= 0 || string.IsNullOrWhiteSpace(project)) return 0;
            return Math.Min(Math.Max(0, percent - Used(project, p)), p.Remaining);
        }
    }
}
