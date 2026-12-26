using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// What the things in a list are called, so that "the ammo of the Sword in the bag" can be found again when the list has another order. Told by the thing's own name, by what its fields say it is, or by its class when no other thing in the list is one.
    /// </summary>
    public sealed class Nametags
    {
        const int Most = 5000;
        readonly Shapes s; readonly Proc p; readonly Dictionary<long, string> had = new(); DateTime since;
        public Nametags(Shapes s, Proc p)
        {
            this.s = s;
            this.p = p;
        }

        /// <summary>What a field of an object says it is: a text, a word from a list, or the name of the thing it leads to. Null when it says nothing.</summary>
        public string Said(long obj, Field f)
        {
            var e = s.Engine;
            int size = Values.Size(f.Kind, p.PtrSize);
            if (size is < 1 or > 8)
                return null;
            long at = f.In(p, obj);
            var b = p.Read(at, size);
            if (f.Names != 0)
                return e.Word(f.Names, size switch
                {
                    1 => b[0],
                    2 => BitConverter.ToInt16(b),
                    4 => BitConverter.ToInt32(b),
                    _ => BitConverter.ToInt64(b)
                }, size);
            if (f.Kind != Kind.Pointer)
                return null;
            if (Quoted(s.Show(f, b)) is { } own)
                return own;
            long to = p.ReadPtr(at);
            return to == 0 ? null : Name(to);
        }
        static string Quoted(string s) => s?.Length is > 2 and < 80 && s[0] == '"' ? s[1..^1] : null;
        /// <summary>The name an object goes by: Unity's own, or a text in it that is called name, id or key.</summary>
        public string Name(long o)
        {
            lock (had)
            {
                // objects come and go, and some runtimes move them about
                if (had.Count > 20000 || DateTime.UtcNow - since > TimeSpan.FromSeconds(5))
                {
                    had.Clear();
                    since = DateTime.UtcNow;
                }
                if (had.TryGetValue(o, out var known))
                    return known;
            }
            var e = s.Engine;
            var says = (e as UnityView)?.Called(o);
            if (string.IsNullOrEmpty(says) && e.Get(e.ClassAt(o))?.Fields is { } fs)
                says = fs.Where(x => !x.Static && x.Kind == Kind.Pointer && Cheats.Naming(x.Name)).OrderBy(x => x.Name.Length).Select(x => Quoted(s.Show(x, p.Read(x.In(p, o), p.PtrSize)))).FirstOrDefault(t => t != null);
            if (says == "")
                says = null;
            lock (had)
                had[o] = says;
            return says;
        }

        static IEnumerable<Field> Tagged(IEngine e, long k) => (e.Get(k)?.Fields?.Where(f => !f.Static && (f.Names != 0 || f.Kind == Kind.Pointer) && Cheats.Tagging(f.Name)) ?? Array.Empty<Field>()).OrderByDescending(f => Cheats.Words(f.Name)[^1] is "id" or "type" or "name");
        /// <summary>What there is so and so many of, for an object that is a thing and its number: carrots, for a slot with an id and a count. Null when it doesn't say.</summary>
        public string Thing(long o)
        {
            var e = s.Engine;
            return e.ClassAt(o) is var k and not 0 ? Tagged(e, k).Take(4).Select(f => Said(o, f)).FirstOrDefault(t => t != null && Fits(t) && !long.TryParse(t, out _)) : null;
        }

        /// <summary>What everything in a list is called, once for each way of telling them apart, the best first. Null for those that have no name that way.</summary>
        IEnumerable<string[]> Of(Held h)
        {
            if (h.Key != null || h.Count is < 1 or > Most || h.Size > 4096)
                yield break;
            string[] All(Func<int, string> name) => Enumerable.Range(0, (int)h.Count).Select(i => { try { return name(i); } catch (Exception x) when (x is BadAddress or InvalidOperationException) { return null; } }).ToArray();
            if (!h.Plain)
            {
                if (h.Tag is { } word)
                    yield return All(i => Said(h.At(i), word));
                foreach (var f in h.Parts.Where(f => f.Kind == Kind.Pointer).OrderByDescending(f => Cheats.Tagging(f.Name)).Take(3))
                    yield return All(i => Said(h.At(i), f));
                yield break;
            }
            if (h.Parts[0].Kind != Kind.Pointer || h.Each != null)
                yield break;
            var e = s.Engine;
            var those = Enumerable.Range(0, (int)h.Count).Select(i => p.ReadPtr(h.At(i))).ToArray();
            var kinds = those.Select(o => o == 0 ? 0 : e.ClassAt(o)).ToArray();
            yield return All(i => kinds[i] == 0 ? null : Name(those[i]));
            foreach (var tag in kinds.Where(k => k != 0).Distinct().Take(50).SelectMany(k => Tagged(e, k)).Select(f => f.Name).Distinct().Take(6))
                yield return All(i => kinds[i] == 0 ? null : e.Get(kinds[i])?.Fields?.FirstOrDefault(f => !f.Static && f.Name == tag) is { } f ? Said(those[i], f) : null);
            yield return All(i => kinds[i] == 0 ? null : Cheats.Last(e.Get(kinds[i])?.Name ?? ""));
        }
        /// <summary>A name nothing else in the list has; null when there is none that can stand in a way.</summary>
        public string One(Held h, long i)
        {
            foreach (var l in Of(h))
                if (l[i] is { } n && Fits(n) && !long.TryParse(n, out _) && l.Count(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) == 1)
                    return n;
            return null;
        }
        public static bool Fits(string name) => name.Length is > 0 and < 80 && name.IndexOfAny(new[] { '[', ']', '"', '\\', '\n' }) < 0;
        /// <summary>Which one in a list has this name; -1 when none has. The first of several, when they can't be told apart in any way.</summary>
        public long Find(Held h, string name)
        {
            long any = -1;
            foreach (var l in Of(h))
            {
                int i = Array.FindIndex(l, x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
                if (i < 0)
                    continue;
                if (Array.FindIndex(l, i + 1, x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)) < 0)
                    return i;
                if (any < 0)
                    any = i;
            }
            return any;
        }
    }
}
