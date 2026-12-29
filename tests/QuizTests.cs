using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SlotDesk;

namespace SlotDeskTest
{
    internal static class QuizTests
    {
        static int checks;

        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            ++checks;
        }

        static void Score(string reply, string bits)
        {
            bool[] result = QualityQuiz.Grade(reply);
            Check(result.Length == 8 && string.Concat(result.Select(x => x ? "1" : "0")) == bits, "score " + bits);
        }

        static void Reject(string text)
        {
            try { QualityQuiz.Grade(text); }
            catch (FormatException) { ++checks; return; }
            throw new Exception("invalid response was scored");
        }

        // Independently recalculate all eight answers using fixed test input only.
        static void Answers()
        {
            var expected = QualityQuiz.Expected;
            Check(QualityQuiz.Version == "quiz-1" && expected.Length == 8 && QualityQuiz.Labels.Length == 8, "schema");
            int a = 2, b = 5;
            foreach (int x in new[] { 3, 1, 4, 1, 5 })
            {
                int old = a;
                a = b - x;
                b = old + b * 2 - (a % 2 == 0 ? a : 0);
            }
            Check(expected[0] == (b - a).ToString(), "q1");

            var rows = from posA in Enumerable.Range(1, 4)
                       let posC = posA + 1
                       from posB in Enumerable.Range(1, 3)
                       let posD = posB + 2
                       from posE in Enumerable.Range(2, 3)
                       let row = new[] { posA, posB, posC, posD, posE }
                       where posD > posC && row.Distinct().Count() == 5
                       select new string("ABCDE".OrderBy(ch => row[ch - 'A']).ToArray());
            Check(expected[1] == rows.Single(), "q2 unique order");
            Check(expected[2] == (8 * (12 - 2) + 5 * (7 - 1) - 7 * (9 - 1) - 9 * (6 - 2)).ToString(), "q3");
            var seen = new HashSet<char>();
            var kept = "aB2aC3b4A5cD6".Reverse().Where(c => char.IsLetter(c) && seen.Add(char.ToUpperInvariant(c)));
            Check(expected[3] == new string(kept.ToArray()), "q4");
            int[] paths = { 4 + 5 + 3, 4 + 4 + 3, 6 + 4 + 3, 6 + 8 };
            Check(expected[4] == paths.Max().ToString(), "q5");
            int count = Enumerable.Range(1, 180).Count(n => (n % 4 == 0 || n % 6 == 0) && n % 10 != 0);
            Check(expected[5] == count.ToString(), "q6");
            var last = "ABCADCEDB".Reverse().Distinct().Take(3).Reverse();
            Check(expected[6] == new string(last.ToArray()), "q7");
            string[] words = { "tea", "plum", "apricot", "kiwi", "fig", "banana" };
            var letters = words.Where(w => w.Length % 2 == 0).OrderBy(w => w, StringComparer.Ordinal)
                .Select(w => char.ToUpperInvariant(w.Last()).ToString());
            Check(expected[7] == string.Join("|", letters) + "!", "q8");
        }

        public static void Main()
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Answers();
            const string good = @"{""q1"":93,""q2"":""ACBED"",""q3"":18,""q4"":""DcAb"",""q5"":14,""q6"":48,""q7"":""EDB"",""q8"":""A|I|M!""}";
            const string fence = "\u0060\u0060\u0060";
            Score(good, "11111111");
            Score(" \n" + fence + "JSON\r\n" + good + "\r\n" + fence + "\t", "11111111");
            Score(fence + "\n" + good + "\n" + fence, "11111111");
            Score(@"{""q6"":""48.00"",""q5"":1.4e1,""q3"":""18"",""q1"":""9.3e1""}", "10101100");
            Score(@"{""q2"":""ACBED"",""q4"":""DCAB"",""q8"":""A|I|M! "",""q9"":0}", "01000000");
            Score(@"{""q1"":false,""q3"":[],""q4"":{},""q6"":null,""q7"":""EDB""}", "00000010");
            Score(@"{""q1"":""100-7"",""q3"":""18元"",""q5"":13.99,""q6"":""48,0""}", "00000000");
            Score(good.Replace(@"""q5"":14,", ""), "11110111");
            Score(good.Replace("ACBED", "ABCDE"), "10111111");
            Reject(null);
            Reject(" ");
            Reject("service unavailable");
            Reject(@"{""error"":""unavailable""}");
            Reject(@"{""Q1"":93,""q0"":0,""q9"":9}");
            Reject("[]");
            Reject("{}");
            Reject(@"{""q1"":}");
            Reject("{" + good);
            Reject("text " + good);
            Reject(good + "\n" + good);
            Reject(fence + "json\n" + good);
            Reject(fence + "py\n" + good + "\n" + fence);
            Reject(fence + "json\n" + good + "\n" + fence + "\n" + fence + "json\n" + good + "\n" + fence);
            Reject(new string('x', 20000));
            Console.WriteLine("PASS quiz checks: " + checks);
        }
    }
}
