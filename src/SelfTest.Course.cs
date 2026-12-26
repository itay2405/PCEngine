using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>The lessons are whole, the rooms of the workshop open for the right answer and stay closed for a wrong one, and progress survives.</summary>
        static void CourseTest(bool x64)
        {
            Check("lessons are read", Course.All.Count() >= 25, Course.All.Count().ToString());
            var slips = Course.Slips(x => x == "games" || MainWindow.Has(x)).ToList();
            Check("and are whole", slips.Count == 0, string.Join("\n", slips.Take(20)));
            var q = Course.Find("bytes-and-hex").Questions;
            Check("a typed answer may be written in several ways", q[0].Right("1000") && q[0].Right(" 1,000 ") && q[0].Right("0x3E8") && !q[0].Right("999") && q[1].Right("ff") && !q[1].Right("fe"));

            var file = Path.Combine(Path.GetTempPath(), $"pce-course-{Environment.ProcessId}.txt");
            try
            {
                var (a, b) = (Course.Find("find-your-health"), Course.Find("copies") ?? Course.Find("is-it-the-real-one"));
                File.WriteAllLines(file, new[] { "Find your health", "A lesson that is gone" });
                var one = new Progress(file);
                Check("a finished mission of an older version stays done", one[a].Done && !one[b].Done);
                one[b].Note = "a\ttab, a \\ and\nanother line";
                one[a].Answered = one[b].Marked = true;
                one.Last = b.Id;
                one.Save();
                var two = new Progress(file);
                Check("progress is kept", two.Is(a) && !two.Is(b) && two[b].Marked && two[b].Note == one[b].Note && two.Last == b.Id && File.ReadAllText(file).Contains("A lesson that is gone"), File.ReadAllText(file));
            }
            finally
            {
                File.Delete(file);
            }

            using var g = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, x64 ? "Workshop64.exe" : "Workshop32.exe"), "--quiet") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false });
            try
            {
                using var p = Proc.Open(g);
                string[] Do(string c)
                {
                    g.StandardInput.WriteLine(c);
                    g.StandardInput.Flush();
                    return g.StandardOutput.ReadLine().Split(' ');
                }
                g.StandardOutput.ReadLine();
                long at = p.Export(p.Main, "g_rooms");
                var ids = Enumerable.Range(0, p.I32(p.Export(p.Main, "g_count"))).Select(i => Encoding.ASCII.GetString(p.Read(at + i * 28, 24)).TrimEnd('\0')).ToList();
                var wanted = Course.All.Where(l => l.Room != null).Select(l => l.Room).ToList();
                Check("every room has its lesson, and every lesson its room", !ids.Except(wanted).Any() && !wanted.Except(ids).Any(), string.Join(" ", ids.Except(wanted).Concat(wanted.Except(ids))));
                long[] s = null;
                bool Look(string c = "")
                {
                    var o = Do(c);
                    s = o.Skip(3).Select(x => Convert.ToInt64(x, 16)).ToArray();
                    return o[2] == "1";
                }
                void Room(string id, Action wrong, Action right)
                {
                    int n = ids.IndexOf(id);
                    Look("r" + n);
                    Look();
                    wrong();
                    Thread.Sleep(120);
                    Check($"room {id}: a wrong answer doesn't open it", !Look() && !Look());
                    Look("k8"); // begins anew
                    right();
                    Thread.Sleep(120);
                    Check($"room {id}: the right one does", Look() || Look());
                }
                void I(int spot, int v) => p.Write(s[spot], v);
                Room("copies", () => I(1, 9000), () => I(0, 5000));
                Room("bytes", () => I(0, 70000 - 1), () => I(0, p.I32(s[1])));
                Room("sizes", () => { p.Write(s[0], (byte)254); p.Write(s[1], (short)-1); I(2, -1); }, () => { p.Write(s[0], (byte)255); p.Write(s[1], (short)32767); I(2, int.MaxValue); });
                Room("floats", () => { p.Write(s[0], 451f); p.Write(s[1], .25f); }, () => { p.Write(s[0], 451.5f); p.Write(s[1], .25); });
                Room("bits", () => p.Write(s[0], (byte)0x20), () => p.Write(s[0], (byte)(p.U8(s[0]) + 32)));
                Room("disguise", () => { I(0, 1000); p.Write(s[1], 100f); }, () => { I(0, 100000); p.Write(s[1], 1f); I(2, p.I32(s[2]) + 4000000); });
                Room("text", () => { p.Write(s[0], Encoding.ASCII.GetBytes("OPENED")); p.Write(s[1], Encoding.Unicode.GetBytes("Wanderer")); }, () => { p.Write(s[0], Encoding.ASCII.GetBytes("OPENED")); p.Write(s[1], Encoding.Unicode.GetBytes("Wanderer")); I(2, 8); });
                Room("pointers", () => I(1, 1000), () =>
                {
                    for (int i = 0; i < 4; i++)
                    {
                        long coin = s[0];
                        foreach (var step in new[] { 8, 8 })
                            coin = p.ReadPtr(coin) + step;
                        p.Write(p.ReadPtr(coin) + 4, 1000);
                        if (i < 3)
                            Look("k77");
                    }
                    Thread.Sleep(120);
                });
                Room("lists", () => I(1, 99), () => { Look("k65"); Look("k65"); p.Write(s[1] + 20, 99); p.Write(s[1] + 36, 99); });
                Room("places", () => { I(0, 100); I(1, 100); }, () => { I(0, 100); I(1, 100); I(2, 100); });
                var save = Path.Combine(Path.GetTempPath(), x64 ? "pcengine-workshop-save-64.txt" : "pcengine-workshop-save-32.txt");
                void Write(string x, int more) => File.WriteAllText(save, $"{x}check={x.Sum(c => c) + more}");
                Room("save", () => { Look("k83"); File.WriteAllText(save, File.ReadAllText(save).Replace("250", "100000")); Look("k76"); }, () => { Write("name=Hero;gold=100000;", 0); Look("k76"); });
                File.Delete(save);
                Room("leak", () => { for (int i = 0; i < 40; i++) { I(0, BitConverter.SingleToInt32Bits(80f)); Thread.Sleep(20); Look(); } }, () =>
                {
                    Look("k32");
                    using var d = new Debugger(p);
                    var w = d.Add(s[0], 4, Watch.Write);
                    for (int i = 0; i < 30; i++)
                    {
                        Thread.Sleep(32);
                        Look();
                    }
                    var who = w.Touches.Values.OrderByDescending(t => t.Count).First();
                    Check("one machine drains the tank", w.Touches.Count == 1 && who.Count > 10, $"{w.Touches.Count} {who.Count}");
                    d.Remove(w);
                    var line = Code.Before(p, who.Ip, who.Last, s[0]);
                    p.Write((long)line.IP, Enumerable.Repeat((byte)0x90, line.Length).ToArray());
                    for (int i = 0; i < 110; i++)
                    {
                        Thread.Sleep(32);
                        Look();
                    }
                });
            }
            finally
            {
                g.Kill();
            }
        }
    }
}
