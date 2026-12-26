using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PCEngine
{
    /// <summary>What the player reads for an entry of the game's data. Nobody searches for "Items.Preset_Ajax_Default" who has a "M251s Ajax" in the hand.</summary>
    public sealed partial class RedView
    {
        static readonly string[] Titles = { "displayName", "fullDisplayName", "localizedName" }; Dictionary<long, string> titles; readonly object titling = new();
        /// <summary>The names on the screen by entry, in the language the game runs in. The game itself is asked for them, a few hundred in each frame.</summary>
        Dictionary<long, string> Shown()
        {
            lock (titling)
            {
                if (titles != null)
                    return titles;
                var o = new Dictionary<long, string>();
                if (Data is not (var d and not 0) || MethodNamed("Functions.GetLocalizedText") is not { } ask)
                    return titles = o;
                var keys = new List<(long entry, long key)>();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                LuaMemory.Together(() =>
                {
                    long all = Values_(d);
                    foreach (var (t, _) in Map(d + 0x88))
                        if (PlanOf(t).Lines.Where(l => l.Type.Name == "CName" && Titles.Contains(l.Name)).OrderBy(l => Array.IndexOf(Titles, l.Name)).ToList() is { Count: > 0 } lines)
                            foreach (long r in EntriesOf(new() { t }, int.MaxValue))
                                foreach (var l in lines)
                                    if (LuaMemory.Get(p, r + 0x40, 8, out var id) && LuaMemory.Get(p, r + l.Pos, 8, out var at) && LuaMemory.Get(p, all + Turn(Q(at, 0)), 8, out var key) && Q(key, 0) != 0)
                                    {
                                        keys.Add((Q(id, 0) & 0xFFFFFFFFFF, Q(key, 0)));
                                        break;
                                    }
                });
                var each = keys.Select(k => k.key).Distinct().ToList();
                var said = Each(ask, each.Select(k => "LocKey#" + (ulong)k).ToList());
                var text = new Dictionary<long, string>();
                for (int i = 0; i < each.Count; i++)
                    if (!string.IsNullOrWhiteSpace(said[i]) && !said[i].StartsWith("LocKey#"))
                        text[each[i]] = said[i].Trim();
                foreach (var (entry, key) in keys)
                    if (text.TryGetValue(key, out var s))
                        o[entry] = s;
                Log.Write($"REDengine: {o.Count:N0} entries by what the player reads, {each.Count:N0} texts, {clock.ElapsedMilliseconds} ms");
                return titles = o;
            }
        }
        /// <summary>What the player reads for this entry, null when that isn't known or it has nothing to read.</summary>
        public string TitleOf(long at)
        {
            var t = titles;
            if (t == null)
                return null;
            long r = Behind(at);
            return p.TryRead(r + 0x40, 8, out var b) && t.TryGetValue(BitConverter.ToInt64(b) & 0xFFFFFFFFFF, out var s) ? s : null;
        }

        /// <summary>The entry somebody means: by its own name (Items.money), its checksum, or by what the player reads ("Mantis Blades") when only one is called that, or one of them is the usual one.</summary>
        long IdOf(string word)
        {
            word = word.Trim().Trim('"').Trim();
            if (word is "" or "None")
                return 0;
            if (Address(word) is var a and not 0 && Behind(a) is var r && ClassAt(r) is var t and not 0 && IsEntry(Bare(t)))
                return Ptr(r + 0x40) & 0xFFFFFFFFFF;
            int dots = word.Count(c => c == '.');
            bool plain = dots > 0 && !word.Contains(' ');
            if (word.StartsWith("<TDBID:") || plain && (dots > 1 || Entries().Count == 0 || Entries().ContainsKey(Tweak(word))))
                return Tweak(word); // more dots: a single value of an entry
            var same = Shown().Where(x => x.Value.Equals(word, StringComparison.OrdinalIgnoreCase)).Select(x => (id: x.Key, name: TweakName(x.Key))).OrderBy(x => x.name[0] == '<').ThenBy(x => x.name, StringComparer.Ordinal).ToList();
            if (same.Count == 1)
                return same[0].id;
            if (same.Where(x => x.name.EndsWith("_Default")).ToList() is { Count: 1 } usual)
                return usual[0].id;
            throw new ArgumentException(same.Count == 0 ? $"The game's data has no entry \"{word}\". Look for a part of it in Classes." : $"{same.Count} entries are called \"{word}\": {string.Join(", ", same.Take(8).Select(x => x.name))}{(same.Count > 8 ? " and more" : "")}. Take one of these.");
        }

        /// <summary>One function that takes a text and answers with one, for many texts.</summary>
        long aside; string[] Each(GameMethod m, IReadOnlyList<string> given)
        {
            const int AtOnce = 200;
            var o = new string[given.Count];
            lock (calling)
            {
                var (call, had) = (mem, used);
                if (aside == 0)
                    aside = p.Alloc(Room + 0x4000, exe.Base);
                mem = aside;
                try
                { /* another call may be half made, and ask for a name */
                    long f = m.Id, back = Ptr(Ptr(f + 0x18)), self = Roots().Select(x => x.at).FirstOrDefault(x => x != 0);
                    var takes = Type(Ptr(List(f + 0x28)[0]));
                    if (Type(back).Name != "String" || self == 0)
                        throw new NotSupportedException("The game's texts can't be asked for yet.");
                    long scriptable;
                    lock (gate)
                        scriptable = byName.GetValueOrDefault("IScriptable");
                    for (int from = 0; from < o.Length; from += AtOnce)
                    {
                        int n = Math.Min(AtOnce, o.Length - from);
                        used = Results + Kept * Slot;
                        long stacks = Take(n * 0x60), args = Take(n * 16), answers = Take(n * 16), texts = Take(n * 32);
                        var s = new byte[n * 0x60];
                        var a = new byte[n * 16];
                        var r = new byte[n * 16];
                        void Put(byte[] b, int at, long v) => BitConverter.GetBytes(v).CopyTo(b, at);
                        for (int i = 0; i < n; i++)
                        {
                            long at = Take(Math.Max(16, takes.Size));
                            p.Write(at, Give(takes, given[from + i], "text"));
                            Put(a, i * 16, takes.At);
                            Put(a, i * 16 + 8, at);
                            Put(r, i * 16, back);
                            Put(r, i * 16 + 8, texts + i * 32);
                            int k = i * 0x60;
                            Put(s, k, At(StackHash));
                            Put(s, k + 0x18, self);
                            Put(s, k + 0x20, self);
                            Put(s, k + 0x28, scriptable);
                            Put(s, k + 0x30, args + i * 16);
                            Put(s, k + 0x38, 1);
                            Put(s, k + 0x40, answers + i * 16);
                        }
                        p.Write(stacks, s);
                        p.Write(args, a);
                        p.Write(answers, r);
                        p.Write(texts, new byte[n * 32]); // an empty text is all zeros
                                                          // push rbx; push rsi; push rdi; sub rsp, 20h; then for each: the call, or the end of the text it gave
                        void Go(long first, int step, Action<Asm> one)
                        {
                            var c = new Asm().Raw(0x53, 0x56, 0x57, 0x48, 0x83, 0xEC, 0x20).Raw(0x48, 0xBB).Q(first).Raw(0xBE).D(n);
                            int top = c.Bytes(0).Length;
                            one(c);
                            c.Raw(0x48, 0x83, 0xC3, (byte)step).Raw(0xFF, 0xCE);
                            int jump = top - (c.Bytes(0).Length + 2);
                            c.Raw(0x75, (byte)(sbyte)jump).Raw(0x48, 0x83, 0xC4, 0x20, 0x5F, 0x5E, 0x5B, 0xC3);
                            long code = mem + Room;
                            p.Write(code, c.Bytes(code));
                            Run(code);
                        }
                        Go(stacks, 0x60, c => c.Raw(0x48, 0xB9).Q(f).Raw(0x48, 0x89, 0xDA).Raw(0x45, 0x31, 0xC0).Raw(0x48, 0xB8).Q(At(NativeHash)).Raw(0xFF, 0xD0));
                        for (int i = 0; i < n; i++)
                            o[from + i] = Text(texts + i * 32);
                        Go(texts, 32, c => c.Raw(0x48, 0xB9).Q(back).Raw(0x48, 0x89, 0xDA).Raw(0x48, 0x8B, 0x01, 0xFF, 0x50, 0x40));
                    }
                }
                finally { (mem, used) = (call, had); }
            }
            return o;
        }
    }
}
