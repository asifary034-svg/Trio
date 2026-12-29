using System;
using System.Web.Script.Serialization;
using SlotDesk;

namespace SlotDeskTest
{
    internal static class AllowanceTests
    {
        const string A = @"C:\示例\Project A";
        const string B = @"D:\Project B";
        static readonly DateTime Start = DateTime.UtcNow;
        static int count;

        static void Check(bool passed, string test)
        {
            if (!passed) throw new Exception(test);
            ++count;
        }

        static Account Sample(int first, int second, int hour = 5)
        {
            return new Account
            {
                First = new Period { Label = "5 小时", Reset = Start.AddHours(hour).ToLocalTime(), Remaining = first },
                Second = new Period { Label = "每周", Reset = Start.AddDays(7).ToLocalTime(), Remaining = second }
            };
        }

        static Allowance Reload(Allowance ledger)
        {
            var json = new JavaScriptSerializer();
            string data = json.Serialize(ledger);
            Check(!data.Contains("\"Tracking\""), "Tracking should be derived");
            return json.Deserialize<Allowance>(data);
        }

        static void Session()
        {
            var ledger = new Allowance();
            var p = Sample(80, 35);
            ledger.Begin(A, Sample(90, 41));
            Check(ledger.Tracking && ledger.Used(A, p.First) == 0, "fresh baseline");
            ledger.Update(p, false);
            Check(ledger.Used(@"c:/示例/project a/", p.First) == 10, "absolute path variants");
            Check(ledger.Used(A, p.Second) == 6, "separate window");
            Check(ledger.Left(A, 25, p.First) == 15, "allocated percentage");
            Check(ledger.Left(A, 100, p.Second) == 35, "remaining capped");
            Check(ledger.Left(A, 4, p.First) == 0, "overspent");
            Check(ledger.Left(A, 0, p.First) == 0 && ledger.Left(B, -1, p.First) == 0, "unallocated");
            Check(ledger.Left(null, 50, p.Second) == 0 && ledger.Left(B, 1, null) == 0, "no project or period");
            ledger.Update(Sample(92, 37), false);
            ledger = Reload(ledger);
            Check(ledger.Tracking && ledger.Used(A.ToLowerInvariant(), p.First) == 10, "session restored");
            ledger.Update(p, false);
            Check(ledger.Used(A, p.First) == 10 && ledger.Used(A, p.Second) == 6, "rebound and repeat");
            ledger.Update(Sample(77, 34), true);
            Check(!ledger.Tracking && ledger.Used(A, p.First) == 13 && ledger.Used(A, p.Second) == 7, "final charge");
            ledger = Reload(ledger);
            ledger.Update(Sample(73, 30), false);
            Check(!ledger.Tracking && ledger.Used(A, p.First) == 13, "idle usage excluded");
            ledger.Begin(B, Sample(75, 32));
            ledger.Update(Sample(72, 28), true);
            Check(ledger.Used(B, p.First) == 1 && ledger.Used(B, p.Second) == 2, "second project after rollback");
            Check(ledger.Used(A, p.First) == 13, "first project unaffected");
            ledger.Begin(A, Sample(70, 28));
            ledger.Update(Sample(68, 26), false);
            ledger.Stop();
            ledger.Update(Sample(60, 20), true);
            Check(ledger.Used(A, p.First) == 15 && ledger.Used(A, p.Second) == 9, "stop preserves usage");
        }

        static void ResetAndMissing()
        {
            var ledger = new Allowance();
            var p = Sample(40, 70);
            var next = Sample(96, 67, 10);
            ledger.Begin(A, Sample(50, 72));
            ledger.Update(p, false);
            Check(ledger.Used(A, next.First) == 0, "new reset unseen");
            ledger.Update(next, false);
            Check(ledger.Used(A, p.First) == 0 && ledger.Used(A, next.First) == 0, "rotation discarded old ledger");
            Check(ledger.Used(A, next.Second) == 5, "weekly interval spans short reset");
            ledger.Update(Sample(90, 65, 10), false);
            ledger.Update(p, false);
            Check(ledger.Used(A, next.First) == 6 && ledger.Used(A, p.First) == 0, "stale response ignored");
            var missing = Sample(10, 12, 10);
            missing.First.Reset = null;
            missing.Second = null;
            ledger.Update(missing, false);
            Check(ledger.Used(A, next.First) == 6 && ledger.Used(A, missing.First) == 0, "unidentified window");
            ledger.Update(null, true);
            Check(!ledger.Tracking && ledger.Used(A, next.First) == 6, "stop after missing sample");
            ledger.Begin(B, missing);
            ledger.Update(Sample(80, 60, 10), false);
            Check(ledger.Used(B, next.First) == 0 && ledger.Used(B, next.Second) == 0, "late baseline");
            ledger.Update(Sample(76, 58, 10), true);
            Check(ledger.Used(B, next.First) == 4 && ledger.Used(B, next.Second) == 2, "late session");
            var pair = Sample(50, 50, 12);
            pair.Second.Reset = pair.First.Reset;
            pair.Second.Label = "1 天";
            ledger.Begin(A, pair);
            pair.First.Remaining = 49;
            pair.Second.Remaining = 46;
            ledger.Update(pair, true);
            Check(ledger.Used(A, pair.First) == 1 && ledger.Used(A, pair.Second) == 4, "labels disambiguate equal resets");
        }

        public static void Main()
        {
            Session();
            ResetAndMissing();
            Console.WriteLine("PASS allowance checks: " + count);
        }
    }
}
