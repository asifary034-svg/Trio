using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace SlotDesk
{
    internal static class QualityQuiz
    {
        public const string Version = "quiz-1";
        public static readonly string[] Labels = {
            "代码追踪", "座次推理", "表格计算", "文本处理",
            "任务排期", "集合计数", "缓存顺序", "精确指令"
        };
        public static readonly string[] Expected = {
            "93", "ACBED", "18", "DcAb", "14", "48", "EDB", "A|I|M!"
        };

        public static string Prompt
        {
            get
            {
                return @"请独立完成以下八题。不要调用任何工具、执行代码、访问任何文件或联网。
只返回一个 JSON 对象，键为小写 q1 到 q8。数值答案写整数，其余答案写字符串。不要写过程、解释、单位或 Markdown 标记。

q1 请手算以下 Python 代码结束时 b - a 的值。每次同时赋值时，右侧均取赋值前的值。
a, b = 2, 5
for x in [3, 1, 4, 1, 5]:
    a, b = b - x, a + 2*b
    if a % 2 == 0:
        b -= a

q2 A、B、C、D、E 五人坐成一排，面向相同方向。以观察者的视角为准，C 紧挨着 A 的右边，B 在 D 左边且两人之间恰有一人，D 在 C 右边，E 不坐两端。从左到右连写五人的大写字母，不加分隔符。

q3 只计状态为完成的订单。每行金额为（发货数减退货数）乘单价。分别汇总两仓金额后，用甲仓总额减去乙仓总额，结果是多少？
仓库  状态  发货数  退货数  单价
甲    完成    12      2      8
乙    完成     9      1      7
甲    取消    11      0      4
乙    完成     6      2      9
甲    完成     7      1      5
乙    取消     3      0      8

q4 对字符串 aB2aC3b4A5cD6 先去掉数字，再将大小写视为同一字母去重。每个字母只保留最后一次出现的位置和原始大小写。把保留下来的字母按原位置从右往左连写。

q5 六项任务可并行，资源不限，所有前置任务完成后即可立即启动。A 用时 4 分钟，B 用时 6 分钟，两者均可在第 0 分钟开始。C 用时 5 分钟，依赖 A。D 用时 4 分钟，依赖 A 和 B。E 用时 3 分钟，依赖 C 和 D。F 用时 8 分钟，依赖 B。全部六项任务最早需要多少分钟完成？

q6 从 1 到 180 的整数中（含两端），有多少个能被 4 或 6 至少一个整除，同时不能被 10 整除？

q7 缓存最初为空，最多保存三项，从左到右为最久未访问到最近访问。每次访问时，若该项已在缓存中，先将它移除。若不在且缓存已满，先移除最左项。随后把本次访问项放到最右端。依次访问 A B C A D C E D B 后，从左到右连写缓存中的大写字母，不加分隔符。

q8 给定单词 tea、plum、apricot、kiwi、fig、banana。只选字母数为偶数的单词，按完整单词的英文字母序升序排列。取每个入选单词的末字母转为大写，用半角竖线 | 连接，末尾紧接一个半角感叹号 !，不要空格。";
            }
        }

        // Only data is decoded. No reply content is evaluated as code.
        static Dictionary<string, object> Decode(string reply)
        {
            const int limit = 16384;
            const string error = "没有收到可评分的 JSON 答案。";
            if (string.IsNullOrWhiteSpace(reply) || reply.Length > limit) throw new FormatException(error);
            string text = reply.Trim();
            const string fence = "\u0060\u0060\u0060";
            if (text.StartsWith(fence, StringComparison.Ordinal))
            {
                int line = text.IndexOf('\n');
                if (line < 3 || line + 4 > text.Length || !text.EndsWith(fence, StringComparison.Ordinal))
                    throw new FormatException(error);
                string lang = text.Substring(3, line - 3).Trim();
                if (lang.Length != 0 && !lang.Equals("json", StringComparison.OrdinalIgnoreCase))
                    throw new FormatException(error);
                text = text.Substring(line + 1, text.Length - line - 4).Trim();
            }
            if (text.Length < 2 || text[0] != '{' || text[text.Length - 1] != '}')
                throw new FormatException(error);
            try
            {
                var json = new JavaScriptSerializer { MaxJsonLength = limit, RecursionLimit = 20 };
                var data = json.DeserializeObject(text) as Dictionary<string, object>;
                if (data != null) return data;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (FormatException) { }
            catch (OverflowException) { }
            throw new FormatException(error);
        }

        static bool Matches(object value, string expected)
        {
            decimal target, answer;
            if (!decimal.TryParse(expected, NumberStyles.None, CultureInfo.InvariantCulture, out target))
                return string.Equals(value as string, expected, StringComparison.Ordinal);
            if (!(value is string || value is int || value is long || value is decimal || value is double))
                return false;
            return decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out answer) && answer == target;
        }

        public static bool[] Grade(string reply)
        {
            var data = Decode(reply);
            bool found = false;
            var scores = new bool[Expected.Length];
            for (int i = 0; i < scores.Length; ++i)
            {
                object answer;
                if (!data.TryGetValue("q" + (i + 1).ToString(CultureInfo.InvariantCulture), out answer)) continue;
                found = true;
                scores[i] = Matches(answer, Expected[i]);
            }
            if (!found) throw new FormatException("回复中缺少 q1 到 q8 的答案。");
            return scores;
        }
    }
}
