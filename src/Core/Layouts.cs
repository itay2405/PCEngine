using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>What the user said about one field: its name, how to read it, and what it leads to.</summary>
    public class Named
    {
        public string Class
        {
            get; set;
        }
        public int Offset
        {
            get; set;
        }
        public string Name
        {
            get; set;
        }
        public Kind Kind
        {
            get; set;
        }
        /// <summary>For text, and for a structure that sits right inside this one (Kind Bytes with a Target).</summary>
        public int Length
        {
            get; set;
        }
        /// <summary>The structure a pointer leads to, or the one that starts here.</summary>
        public string Target
        {
            get; set;
        }
        public Field ToField(string owner, int at = 0) => new() { Name = Name == "" ? null : Name, Offset = at + Offset, Kind = Kind, Length = Length, Target = Target, Owner = owner, Yours = true, Type = Target == null ? Values.Name(Kind) : Target };
    }

    /// <summary>The structures of a game as the user worked them out. Classes the game names itself are found by that name; other memory is given one.</summary>
    public sealed class Layouts
    {
        public readonly List<Named> Names = new(); public readonly ConcurrentDictionary<long, string> Given = new();
        public List<string> Known()
        {
            lock (Names)
                return Names.Select(n => n.Class).Concat(Names.Select(n => n.Target)).Concat(Given.Values).Where(n => n != null).Distinct().OrderBy(n => n).ToList();
        }
        public string Fresh()
        {
            var k = Known();
            int i = 1;
            while (k.Contains("Struct" + i))
                i++;
            return "Struct" + i;
        }
        public List<Named> Of(string cls)
        {
            lock (Names)
                return Names.Where(n => n.Class == cls).ToList();
        }
        public void Set(string cls, int offset, Named n)
        {
            lock (Names)
            {
                Names.RemoveAll(f => f.Class == cls && f.Offset == offset);
                if (n != null)
                {
                    n.Class = cls;
                    n.Offset = offset;
                    Names.Add(n);
                }
            }
        }
        public void Rename(string from, string to)
        {
            lock (Names)
                foreach (var n in Names)
                {
                    if (n.Class == from)
                        n.Class = to;
                    if (n.Target == from)
                        n.Target = to;
                }
            foreach (var (a, n) in Given)
                if (n == from)
                    Given[a] = to;
        }
    }
}
