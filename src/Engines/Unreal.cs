using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// An Unreal Engine 4/5 game seen through the engine's own reflection, like UnityRuntime for Unity: classes and
    /// properties by name instead of offsets. The name pool and the object array are found by their shape in the exe's
    /// data (no byte signatures), and the layout of the reflection structs is measured on engine classes every UE game
    /// has (Pawn's super is Actor; Actor's first property is PrimaryActorTick at 28h), so engine versions differ freely.
    /// </summary>
    public sealed partial class Unreal
    {
        readonly Proc p;
        long blocks;              // FNamePool's Blocks[] (each block 128 KB of 2-byte-aligned name entries)
        // before 4.23: GNames (TNameEntryArray: 128 chunk pointers, each to 16384 FNameEntry*), properties are UObjects in Children
        public bool Legacy; long gnames; int entryName = 0x10;
        long flat; int flatNum;   // before 4.20: FFixedUObjectArray, one flat array of items
        long[] chunks; int itemSize, objOff; // the object array's chunks (64K FUObjectItems each), one item's size and where its UObject* is
        int chunkCount = 0x10000;
        // measured layout
        public int SuperOff, ChildrenOff, ChildPropsOff, FieldClassOff = 8, ClassNameOff, FieldNextOff, FieldNameOff, PropBase;
        public int PropOffsetOff => PropBase + 0x14;
        public int PropInnerOff => PropBase + 0x40;   // FBoolProperty's FieldSize/ByteOffset/ByteMask/FieldMask, FObjectProperty's class, FStructProperty's struct
        const int ObjClass = 0x10, ObjName = 0x18, ObjOuter = 0x20, UFieldNext = 0x28;

        Unreal(Proc p)
        {
            this.p = p;
        }
        /// <summary>Why For() returned null the last time (for --udump).</summary>
        public static string Why;

        /// <summary>The game's Unreal runtime, or null if this isn't an Unreal game (or a version PCEngine can't read).</summary>
        public static Unreal For(Proc p)
        {
            var u = new Unreal(p);
            try
            {
                return u.Find() ? u : null;
            }
            catch (BadAddress) { return null; }
        }

        bool Find()
        {
            // a modular build (one DLL per engine module, like Satisfactory) keeps the name pool in Core and the object array in CoreUObject
            var mods = new[] { p.Main }.Concat(p.Modules().Where(x => x.Name.EndsWith("-Core-Win64-Shipping.dll", StringComparison.OrdinalIgnoreCase)
                || x.Name.EndsWith("-CoreUObject-Win64-Shipping.dll", StringComparison.OrdinalIgnoreCase))).ToList();
            var m = p.Main;
            var img = p.Image(m);
            foreach (var mod in mods)
            {
                if (blocks != 0)
                    break;
                m = mod;
                img = mod == p.Main ? img : p.Image(mod);
                // FNamePool: lock (8), CurrentBlock, CurrentByteCursor, Blocks[]; Blocks[0..CurrentBlock] set, the next one empty,
                // and block 0 starts with "None"
                for (int i = 0; i + 0x10 + 8 * 4 <= img.Length && blocks == 0; i += 8)
                {
                    int cur = BitConverter.ToInt32(img, i + 8), cursor = BitConverter.ToInt32(img, i + 0xC);
                    if (cur < 1 || cur > 8191 || cursor <= 0 || cursor > 0x20000 || i + 0x10 + (cur + 2) * 8 > img.Length)
                        continue;
                    bool shape = true;
                    for (int b = 0; b <= cur && shape; b++)
                    {
                        long v = BitConverter.ToInt64(img, i + 0x10 + b * 8);
                        shape = v > 0x10000 && (v & 1) == 0 && v < 0x7FFFFFFFFFFF;
                    }
                    if (!shape || BitConverter.ToInt64(img, i + 0x10 + (cur + 1) * 8) != 0)
                        continue;
                    var b0 = BitConverter.ToInt64(img, i + 0x10);
                    if (p.TryRead(b0, 6, out var head) && Encoding.ASCII.GetString(head, 2, 4) == "None")
                        blocks = m.Base + i + 0x10;
                }
            }
            m = p.Main;
            img = p.Image(m);
            if (blocks == 0 && !FindGNames(m, img))
            {
                Why = "no name pool and no GNames";
                return false;
            }
            foreach (var mod in mods)
            {
                if (chunks != null)
                    break;
                m = mod;
                img = p.Image(mod);
                // FChunkedFixedUObjectArray: Objects (chunk table), PreAllocatedObjects, MaxElements, NumElements, MaxChunks, NumChunks
                for (int i = 0; i + 0x20 <= img.Length && chunks == null; i += 8)
                {
                    int max = BitConverter.ToInt32(img, i + 0x10), num = BitConverter.ToInt32(img, i + 0x14), maxChunks = BitConverter.ToInt32(img, i + 0x18), n = BitConverter.ToInt32(img, i + 0x1C);
                    if (num < 1000 || num > max || max > 0x4000000 || n != (num + 0xFFFF) / 0x10000 || maxChunks < n || maxChunks > 0x1000)
                        continue;
                    long table = BitConverter.ToInt64(img, i);
                    if (table < 0x10000 || !p.TryRead(table, n * 8, out var t))
                        continue;
                    var list = Enumerable.Range(0, n).Select(c => BitConverter.ToInt64(t, c * 8)).ToArray();
                    var shape = ItemShape(list[0], 0);
                    if (shape != null)
                    {
                        chunks = list;
                        (itemSize, objOff) = shape.Value;
                        this.table = m.Base + i;
                    }
                }
                // before 4.20: Objects, MaxElements, NumElements
                for (int i = 0; i + 0x10 <= img.Length && chunks == null && Legacy; i += 8)
                {
                    int max = BitConverter.ToInt32(img, i + 8), num = BitConverter.ToInt32(img, i + 0xC);
                    if (num < 1000 || num > max || max > 0x4000000)
                        continue;
                    long objs = BitConverter.ToInt64(img, i);
                    if (objs < 0x10000 || objs > 0x7FFFFFFFFFFF)
                        continue;
                    var shape = ItemShape(objs, 0);
                    if (shape != null)
                    {
                        (itemSize, objOff) = shape.Value;
                        flat = m.Base + i;
                        FlatChunks();
                    }
                }
            }
            // some builds keep the table where it can't be read: find the chunks themselves (each its own allocation)
            if (chunks == null)
                ScanChunks();
            if (chunks == null)
            {
                Why = $"no object array (names at {blocks:X})";
                return false;
            }
            return Measure();
        }

        /// <summary>The (item size, UObject* offset) under which a chunk's first items hold objects with the right indexes.</summary>
        (int, int)? ItemShape(long chunk, int first)
        {
            if (!p.TryRead(chunk, 0x20 * 10, out var b))
                return null;
            foreach (var size in new[] { 0x18, 0x10, 0x20 })
                foreach (var off in new[] { 0, 0x10, 8 })
                {
                    int ok = 0, bad = 0;
                    for (int k = 1; k <= 8; k++)
                    {
                        long o = BitConverter.ToInt64(b, k * size + off);
                        if (o == 0)
                            continue;
                        if (p.TryRead(o + 0xC, 4, out var x) && BitConverter.ToInt32(x, 0) == first + k)
                            ok++;
                        else
                            bad++;
                    }
                    if (ok >= 4 && bad == 0)
                        return (size, off);
                }
            return null;
        }

        long table;
        /// <summary>The flat array cut into 64K-item pieces, so the rest of the code reads it like chunks.</summary>
        void FlatChunks()
        {
            long objs = p.ReadPtr(flat);
            flatNum = p.I32(flat + 0xC);
            chunks = Enumerable.Range(0, (flatNum + chunkCount - 1) / chunkCount).Select(c => objs + (long)c * chunkCount * itemSize).ToArray();
        }

        /// <summary>
        /// GNames before 4.23: the code that allocates its 408h-byte chunk table (mov ecx,408h) loads or tests the global
        /// pointer just before; the table's first chunk's first entry is "None".
        /// </summary>
        bool FindGNames(Module m, byte[] img)
        {
            for (int i = 16; i + 5 <= img.Length; i++)
            {
                if (img[i] != 0xB9 || img[i + 1] != 0x08 || img[i + 2] != 0x04 || img[i + 3] != 0 || img[i + 4] != 0)
                    continue;
                for (int back = 7; back <= 24; back++)
                {
                    int at = i - back;
                    bool load = img[at] == 0x48 && img[at + 1] == 0x8B && (img[at + 2] & 0xC7) == 0x05;   // mov r64,[rip+x]
                    bool test = img[at] == 0x48 && img[at + 1] == 0x83 && img[at + 2] == 0x3D;           // cmp qword [rip+x],0
                    if (!load && !test)
                        continue;
                    long global = m.Base + at + (test ? 8 : 7) + BitConverter.ToInt32(img, at + 3);
                    if (!p.TryRead(global, 8, out var g) || !p.TryRead(BitConverter.ToInt64(g, 0), 8, out var c0) || !p.TryRead(BitConverter.ToInt64(c0, 0), 8, out var e0))
                        continue;
                    long entry = BitConverter.ToInt64(e0, 0);
                    foreach (var off in new[] { 0x10, 0xC, 0x8 })
                        if (p.TryRead(entry + off, 5, out var n) && Encoding.ASCII.GetString(n) == "None\0")
                        {
                            gnames = BitConverter.ToInt64(g, 0);
                            entryName = off;
                            Legacy = true;
                            return true;
                        }
                }
            }
            return FindGNamesByData(m, img);
        }

        /// <summary>
        /// When the allocating code can't be read (protected exes): the first name chunk is a 128 KB allocation of its own
        /// whose first entry is "None" (index 0) and second has index 1 (stored as 2); GNames is the image global whose
        /// table starts with that chunk.
        /// </summary>
        bool FindGNamesByData(Module m, byte[] img)
        {
            long chunk0 = 0;
            foreach (var (at, size) in p.Regions(true))
            {
                if (size < 0x20000 || !p.TryRead(at, 16, out var head))
                    continue;
                long e0 = BitConverter.ToInt64(head, 0), e1 = BitConverter.ToInt64(head, 8);
                if (e0 < 0x10000 || e1 < 0x10000 || !p.TryRead(e0, 0x15, out var a) || !p.TryRead(e1, 4, out var b))
                    continue;
                if (BitConverter.ToInt32(a, 0) != 0 || BitConverter.ToInt32(b, 0) != 2)
                    continue;
                foreach (var off in new[] { 0x10, 0xC, 0x8 })
                    if (Encoding.ASCII.GetString(a, off, 5) == "None\0")
                    {
                        chunk0 = at;
                        entryName = off;
                        break;
                    }
                if (chunk0 != 0)
                    break;
            }
            if (chunk0 == 0)
                return false;
            for (int i = 0; i + 8 <= img.Length; i += 8)
            {
                long v = BitConverter.ToInt64(img, i);
                if (v < 0x10000 || v > 0x7FFFFFFFFFFF || (v & 7) != 0)
                    continue;
                if (p.TryRead(v, 8, out var c) && BitConverter.ToInt64(c, 0) == chunk0 && p.TryRead(v + 0x400, 8, out var cnt))
                {
                    int num = BitConverter.ToInt32(cnt, 0), nch = BitConverter.ToInt32(cnt, 4);
                    if (num > 1000 && nch == (num + 16383) / 16384)
                    {
                        gnames = v;
                        Legacy = true;
                        return true;
                    }
                }
            }
            return false;
        }
        /// <summary>Re-reads the chunk list (the array grows a chunk at a time).</summary>
        void ScanChunksOrTable()
        {
            if (flat != 0)
            {
                FlatChunks();
                return;
            }
            if (table != 0)
            {
                int n = p.I32(table + 0x1C);
                var t = p.Read(p.ReadPtr(table), n * 8);
                chunks = Enumerable.Range(0, n).Select(c => BitConverter.ToInt64(t, c * 8)).ToArray();
            }
            else
                ScanChunks();
        }

        void ScanChunks()
        {
            var found = new SortedDictionary<int, long>();
            foreach (var (at, size) in p.Regions(true))
            {
                if ((at & 0xFFFF) != 0 || size < 0x10000 * 0x10)
                    continue;
                if (!p.TryRead(at, 0x20 * 10, out var b))
                    continue;
                foreach (var size_ in new[] { 0x18, 0x10, 0x20 })
                    foreach (var off in new[] { 0, 0x10, 8 })
                    {
                        long o = BitConverter.ToInt64(b, size_ + off); // item 1
                        if (o < 0x10000 || !p.TryRead(o + 0xC, 4, out var x))
                            continue;
                        int idx = BitConverter.ToInt32(x, 0);
                        if (idx < 1 || (idx & 0xFFFF) != 1)
                            continue;
                        var shape = ItemShape(at, idx - 1);
                        if (shape == (size_, off) && !found.ContainsKey(idx >> 16))
                        {
                            found[idx >> 16] = at;
                            itemSize = size_;
                            objOff = off;
                        }
                    }
            }
            if (found.Count == 0 || found.Keys.Last() != found.Count - 1)
                return; // chunks 0..n-1, none missing
            chunks = found.Values.ToArray();
        }

        bool Measure()
        {
            long actor = FindClass("Actor"), pawn = FindClass("Pawn");
            if (actor == 0 || pawn == 0)
            {
                Why = $"no Actor/Pawn class ({index?.Count} objects indexed, name 0 = {Name(0)})";
                return false;
            }
            for (int o = 0x28; o <= 0x80 && SuperOff == 0; o += 8)
                if (p.ReadPtr(pawn + o) == actor)
                    SuperOff = o;
            if (Legacy)
                return MeasureLegacy(actor);
            for (int o = 0x30; o <= 0x98 && ChildPropsOff == 0; o += 8)
            {
                var f = p.ReadPtr(actor + o);
                if (f > 0x10000 && p.TryRead(f + 0x10, 8, out var owner) && (BitConverter.ToInt64(owner, 0) & ~7L) == actor)
                    ChildPropsOff = o; // the owner may be tagged (low bit: a UObject)
            }
            if (SuperOff == 0 || ChildPropsOff == 0)
            {
                var sb = new StringBuilder($"layout: super {SuperOff:X}, props {ChildPropsOff:X}; Actor {actor:X}:");
                for (int o = 0x28; o <= 0xB8; o += 8)
                {
                    var v = p.ReadPtr(actor + o);
                    sb.Append($"\n +{o:X} {v:X}");
                    if (v > 0x10000 && p.TryRead(v, 0x40, out var d))
                        for (int j = 0; j < 0x40; j += 8)
                            sb.Append($" {BitConverter.ToInt64(d, j):X}");
                }
                Why = sb.ToString();
                return false;
            }
            ChildrenOff = ChildPropsOff - 8;
            var first = p.ReadPtr(actor + ChildPropsOff);
            foreach (var (next, name) in new[] { (0x20, 0x28), (0x18, 0x20) })
            {
                if (Name(p.I32(first + name)) != "PrimaryActorTick")
                    continue;
                FieldNextOff = next;
                FieldNameOff = name;
                PropBase = name + 0x10;
                ClassNameOff = new[] { 0, 8 }.FirstOrDefault(o => Name(p.I32(p.ReadPtr(first + FieldClassOff) + o)) == "StructProperty"); // FFieldClass: name first, or after a vtable (5.8)
                {
                    int at = p.I32(first + PropOffsetOff);
                    if (at >= 0x28 && at <= 0x40)
                        return true;
                } // 0x28 in stock engines; Sifu's Actor has a field before it
            }
            Why = $"first Actor property: {Name(p.I32(first + 0x28))} / {Name(p.I32(first + 0x20))}";
            return false;
        }

        /// <summary>UProperty layout: Children is the first pointer after the super whose fields are owned (Outer) by the class.</summary>
        bool MeasureLegacy(long actor)
        {
            for (int o = SuperOff + 8; o <= 0x98 && ChildrenOff == 0; o += 8)
            {
                var f = p.ReadPtr(actor + o);
                if (f > 0x10000 && p.TryRead(f + ObjOuter, 8, out var outer) && BitConverter.ToInt64(outer, 0) == actor)
                    ChildrenOff = o;
            }
            ChildPropsOff = ChildrenOff;
            FieldNextOff = UFieldNext;
            FieldNameOff = ObjName;
            FieldClassOff = ObjClass;
            ClassNameOff = ObjName;
            for (long f = p.ReadPtr(actor + ChildrenOff); f != 0; f = p.ReadPtr(f + UFieldNext))
            {
                if (Name(p.I32(f + ObjName)) != "PrimaryActorTick")
                    continue;
                foreach (var pb in new[] { 0x30, 0x38 })
                {
                    int at = p.I32(f + pb + 0x14);
                    if (p.I32(f + pb) == 1 && at >= 0x28 && at <= 0x40)
                    {
                        PropBase = pb;
                        return true;
                    }
                } // ArrayDim 1; 0x28 in stock engines, 0x38 in Kakarot
            }
            Why = $"legacy layout: super {SuperOff:X}, children {ChildrenOff:X}, no PrimaryActorTick at 28h";
            return false;
        }

        // ---- names ----
        readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> names = new();
        public string Name(int index)
        {
            if (names.TryGetValue(index, out var s))
                return s;
            if (Legacy)
            {
                if (index < 0 || index >= 128 * 16384)
                    return null;
                long chunk = p.ReadPtr(gnames + (index / 16384) * 8);
                if (chunk == 0)
                    return null;
                long entry = p.ReadPtr(chunk + (index % 16384) * 8);
                if (entry == 0)
                    return null;
                bool wide = (p.I32(entry) & 1) != 0;
                if (!p.TryRead(entry + entryName, wide ? 512 : 256, out var raw))
                    raw = p.Read(entry + entryName, 64);
                if (wide)
                {
                    int n = 0;
                    while (n + 1 < raw.Length && (raw[n] | raw[n + 1]) != 0)
                        n += 2;
                    s = Encoding.Unicode.GetString(raw, 0, n);
                }
                else
                {
                    int n = Array.IndexOf(raw, (byte)0);
                    s = Encoding.ASCII.GetString(raw, 0, n < 0 ? raw.Length : n);
                }
                return names[index] = s;
            }
            long block = p.ReadPtr(blocks + (index >> 16) * 8);
            if (block == 0)
                return null;
            long e = block + (index & 0xFFFF) * 2;
            int head = BitConverter.ToUInt16(p.Read(e, 2), 0), len = head >> 6;
            if (len <= 0 || len > 1024)
                return null;
            s = (head & 1) != 0 ? Encoding.Unicode.GetString(p.Read(e + 2, len * 2)) : Encoding.ASCII.GetString(p.Read(e + 2, len));
            names[index] = s;
            return s;
        }
        /// <summary>An object's name (without its _N number).</summary>
        string SafeName(int i)
        {
            try
            {
                return Name(i) ?? "";
            }
            catch (BadAddress) { return ""; }
        }
        public string NameOf(long obj) => obj == 0 ? null : Name(p.I32(obj + ObjName));
        public long ClassOf(long obj) => p.ReadPtr(obj + ObjClass);
        public long OuterOf(long obj) => p.ReadPtr(obj + ObjOuter);
        public long SuperOf(long cls) => p.ReadPtr(cls + SuperOff);
        public string Package(long obj)
        {
            long o = obj, up;
            int n = 0;
            while ((up = OuterOf(o)) != 0 && n++ < 32)
                o = up;
            return NameOf(o);
        }

        // ---- objects ----
        struct Entry
        {
            public long Obj, Cls; public int Name, Flags;
        }
        sealed class Census
        {
            public List<Entry> All; public Dictionary<string, List<int>> ByName; public DateTime At;
        }
        volatile Census census; readonly object walking = new(); /* replaced as one, because scripts, cheats and panels all read it at once */ List<Entry> index => census?.All;

        /// <summary>Reads every live object's class and name once (rebuilt when asked to and older than 2 s).</summary>
        internal double Fresh = 2; /* seconds */
        Census Index(bool fresh = false)
        {
            bool Good() => census is { } c && !(fresh && (DateTime.Now - c.At).TotalSeconds > Fresh);
            if (Good())
                return census;
            lock (walking)
                return Good() ? census : census = Walk(fresh);
        }
        Census Walk(bool fresh)
        {
            var list = new List<Entry>();
            var map = new Dictionary<string, List<int>>();
            if (fresh && index != null)
                ScanChunksOrTable();
            for (int c = 0; c < chunks.Length; c++)
            {
                int want = flat != 0 ? Math.Min(chunkCount, flatNum - c * chunkCount) : chunkCount;
                if (!p.TryRead(chunks[c], want * itemSize, out var items))
                    items = p.Read(chunks[c], 0x1000 / itemSize * itemSize);
                int n = items.Length / itemSize;
                for (int i = 0; i < n; i++)
                {
                    long o = BitConverter.ToInt64(items, i * itemSize + objOff);
                    if (o == 0 || !p.TryRead(o + 8, 0x18, out var h))
                        continue;
                    var e = new Entry { Obj = o, Flags = BitConverter.ToInt32(h, 0), Cls = BitConverter.ToInt64(h, 8), Name = BitConverter.ToInt32(h, 0x10) };
                    if (BitConverter.ToInt32(h, 4) != c * chunkCount + i)
                        continue; // a stale slot
                    var nm = Name(e.Name);
                    if (nm == null)
                        continue;
                    if (!map.TryGetValue(nm, out var l))
                        map[nm] = l = new List<int>();
                    l.Add(list.Count);
                    list.Add(e);
                }
            }
            return new Census { All = list, ByName = map, At = DateTime.Now };
        }

        static bool IsClassKind(string k) => k == "Class" || k == "BlueprintGeneratedClass" || k == "WidgetBlueprintGeneratedClass" || k == "AnimBlueprintGeneratedClass" || k == "ScriptStruct" || k == "UserDefinedStruct" || (k?.EndsWith("GeneratedClass") ?? false);
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> classes = new();

        /// <summary>Every class and struct the game has loaded.</summary>
        /// <summary>Walks through all objects anew.</summary>
        public void Renew()
        {
            lock (walking)
                census = Walk(true);
        } /// <summary>What was remembered of classes that may be gone.</summary>
        public void Forget()
        {
            props.Clear();
            classes.Clear();
            kinds.Clear();
            functions.Clear();
        }
        public List<long> AllClasses()
        {
            Index();
            return index.Where(e => IsClassKind(NameOf(e.Cls))).Select(e => e.Obj).ToList();
        }
        /// <summary>The address holds a live UObject: its own index leads back to it.</summary>
        public bool IsObject(long o)
        {
            if (o % 8 != 0 || !p.TryRead(o + 0xC, 4, out var b))
                return false;
            int i = BitConverter.ToInt32(b, 0), c = i / chunkCount;
            var at = chunks;
            return i >= 0 && c < at.Length && p.TryRead(at[c] + (long)(i % chunkCount) * itemSize + objOff, 8, out var x) && BitConverter.ToInt64(x, 0) == o;
        }

        /// <summary>A class or struct by name (a Blueprint class's name ends in _C), or 0. Loads on later levels are found by re-indexing.</summary>
        public long FindClass(string name)
        {
            if (classes.TryGetValue(name, out var k) && k != 0 && NameOf(k) == name)
                return k;
            for (int pass = 0; pass < 2; pass++)
            {
                var all = Index(pass == 1);
                if (all.ByName.TryGetValue(name, out var l))
                    foreach (var i in l)
                        if (IsClassKind(NameOf(all.All[i].Cls)))
                            return classes[name] = all.All[i].Obj;
            }
            return 0;
        }

        /// <summary>cls is baseCls or derives from it; false for a class pointer that can't be read (an index entry freed since).</summary>
        public bool IsA(long cls, long baseCls)
        {
            for (int n = 0; cls != 0 && n < 64; n++)
            {
                if (cls == baseCls)
                    return true;
                if (!p.TryRead(cls + SuperOff, 8, out var b))
                    return false;
                cls = BitConverter.ToInt64(b, 0);
            }
            return false;
        }

        /// <summary>Live instances of a class or its subclasses (not the class-default object), re-indexing once if none.</summary>
        public long[] Instances(long cls, int max = 256)
        {
            if (cls == 0)
                return new long[0];
            for (int pass = 0; pass < 2; pass++)
            {
                Index(pass == 1);
                var subs = new Dictionary<long, bool>();
                var found = index.Where(e => (e.Flags & 0x10) == 0 && (subs.TryGetValue(e.Cls, out var y) ? y : subs[e.Cls] = IsA(e.Cls, cls)))
                    .Select(e => e.Obj).Where(o => p.TryRead(o + ObjClass, 8, out _)).Take(max).ToArray();
                if (found.Length > 0)
                    return found;
            }
            return new long[0];
        }
        public long[] Instances(string cls, int max = 256) => Instances(FindClass(cls), max);
        /// <summary>Reads the object list again (at most every 2 s): actors spawned or destroyed since are seen.</summary>
        public void Reindex() => Index(true);
        /// <summary>A class's default object (the one static Blueprint functions are called on), or 0.</summary>
        public long Default(long cls)
        {
            if (cls == 0)
                return 0;
            var all = Index();
            return all.ByName.TryGetValue("Default__" + NameOf(cls), out var l) ? l.Select(i => all.All[i]).Where(e => e.Cls == cls).Select(e => e.Obj).FirstOrDefault() : 0;
        }

        /// <summary>The name pool's index of a string (an FName with number 0, such as a gameplay tag), or -1.</summary>
        public int NameIndex(string name)
        {
            foreach (var kv in names)
                if (kv.Value == name)
                    return kv.Key;
            if (Legacy)
            {
                int count = p.I32(gnames + 128 * 8);
                for (int i = 0; i < count && i < 128 * 16384; i++)
                    if (Name(i) == name)
                        return i;
                return -1;
            }
            var want = Encoding.ASCII.GetBytes(name);
            for (int b = 0; b < 8192; b++)
            {
                long block = p.ReadPtr(blocks + b * 8);
                if (block == 0 || !p.TryRead(block, 0x20000, out var d))
                    break;
                for (int at = 0; at + 2 <= d.Length;)
                {
                    int head = BitConverter.ToUInt16(d, at), len = head >> 6;
                    bool wide = (head & 1) != 0;
                    if (len == 0)
                        break;
                    if (!wide && len == want.Length && at + 2 + len <= d.Length)
                    {
                        int k = 0;
                        while (k < len && d[at + 2 + k] == want[k])
                            k++;
                        if (k == len)
                        {
                            int idx = (b << 16) | (at / 2);
                            names[idx] = name;
                            return idx;
                        }
                    }
                    at = (at + 2 + len * (wide ? 2 : 1) + 1) & ~1;
                }
            }
            return -1;
        }

        // ---- properties ----
        public struct Prop
        {
            public long Field; public int Offset; public string Type; public long Inner; public byte Mask;
        }
        readonly System.Collections.Concurrent.ConcurrentDictionary<(long, string), Prop?> props = new();

        public IEnumerable<long> Fields(long cls)
        {
            for (long f = p.ReadPtr(cls + ChildPropsOff); f != 0; f = p.ReadPtr(f + FieldNextOff))
                if (!Legacy || FieldType(f)?.EndsWith("Property") == true)
                    yield return f; // before 4.23 functions share the list
        }
        /// <summary>A class's own fields: name, type, and the structure or class each leads to. One read a field.</summary>
        public IEnumerable<(string name, string type, long led)> Told(long cls)
        {
            int size = new[] { FieldNextOff, FieldNameOff, FieldClassOff, PropInnerOff }.Max() + 8;
            for (long f = p.ReadPtr(cls + ChildPropsOff), next; f != 0; f = next)
            {
                if (!p.TryRead(f, size, out var b))
                {
                    next = p.ReadPtr(f + FieldNextOff);
                    if (FieldType(f) is { } t && (!Legacy || t.EndsWith("Property")))
                        yield return (FieldName(f), t, t == "StructProperty" ? p.ReadPtr(f + PropInnerOff) : 0);
                    continue;
                }
                next = BitConverter.ToInt64(b, FieldNextOff);
                long kind = BitConverter.ToInt64(b, FieldClassOff);
                if (!kinds.TryGetValue(kind, out var type))
                    kinds[kind] = type = Name(p.I32(kind + ClassNameOff));
                if (type == null || Legacy && !type.EndsWith("Property"))
                    continue;
                if (Name(BitConverter.ToInt32(b, FieldNameOff)) is { } name)
                    yield return (name, type, BitConverter.ToInt64(b, PropInnerOff));
            }
        }
        readonly System.Collections.Concurrent.ConcurrentDictionary<long, string> kinds = new();
        /// <summary>How many live objects are exactly of each class; the ones classes are copied from don't count.</summary>
        public Dictionary<long, int> Counted()
        {
            Index();
            return index.Where(e => (e.Flags & 0x10) == 0).GroupBy(e => e.Cls).ToDictionary(g => g.Key, g => g.Count());
        }
        public string FieldName(long f) => Name(p.I32(f + FieldNameOff));
        public string FieldType(long f) => Name(p.I32(p.ReadPtr(f + FieldClassOff) + ClassNameOff));

        /// <summary>A property of the class or one of its supers, or null.</summary>
        public Prop? Find(long cls, string name)
        {
            if (props.TryGetValue((cls, name), out var r))
                return r;
            for (long c = cls; c != 0 && r == null; c = SuperOf(c))
                foreach (var f in Fields(c))
                    if (FieldName(f) == name)
                    {
                        var t = FieldType(f);
                        r = new Prop { Field = f, Offset = p.I32(f + PropOffsetOff), Type = t, Inner = t == "BoolProperty" ? 0 : p.ReadPtr(f + PropInnerOff), Mask = t == "BoolProperty" ? p.U8(f + PropInnerOff + 2) : (byte)0 };
                        if (t == "BoolProperty")
                        {
                            var q = r.Value;
                            q.Offset += p.U8(f + PropInnerOff + 1);
                            r = q;
                        }
                        break;
                    }
            return props[(cls, name)] = r;
        }
        /// <summary>Offset of a property in a class (or its supers), -1 if it has none.</summary>
        public int Off(long cls, string name) => Find(cls, name)?.Offset ?? -1;

        /// <summary>The address of an object's property; throws BadAddress for a null object or a property its class doesn't have.</summary>
        public long At(long obj, string name)
        {
            if (obj == 0)
                throw new BadAddress(0);
            var o = Off(ClassOf(obj), name);
            if (o < 0)
                throw new BadAddress(obj);
            return obj + o;
        }
        public long Obj(long obj, string name) => p.ReadPtr(At(obj, name));
        public bool Bool(long obj, string name)
        {
            var q = Find(ClassOf(obj), name) ?? throw new BadAddress(obj);
            return (p.U8(obj + q.Offset) & q.Mask) != 0;
        }
        public void Bool(long obj, string name, bool on)
        {
            var q = Find(ClassOf(obj), name) ?? throw new BadAddress(obj);
            var b = p.U8(obj + q.Offset);
            var v = on ? (byte)(b | q.Mask) : (byte)(b & ~q.Mask);
            if (v != b)
                p.Write(obj + q.Offset, v);
        }

        /// <summary>An FString (data, length with the null, capacity).</summary>
        public string FString(long at)
        {
            if (!p.TryRead(at, 16, out var b))
                return null;
            long data = BitConverter.ToInt64(b, 0);
            int n = BitConverter.ToInt32(b, 8), max = BitConverter.ToInt32(b, 12);
            if (data == 0 || n <= 0 || n > max || n > 4096 || !p.TryRead(data, n * 2, out var c) || BitConverter.ToUInt16(c, (n - 1) * 2) != 0)
                return null;
            return Encoding.Unicode.GetString(c, 0, (n - 1) * 2);
        }
        /// <summary>
        /// The string an FText shows. Its text data's layout differs between engine versions, so this looks in it for the
        /// shared FString of the display string (a pointer to a valid FString), reading at most two levels deep.
        /// </summary>
        public string Text(long ftext) => TextAt(ftext) is var at and not 0 ? FString(at) : null;
        public long TextAt(long ftext)
        {
            long data = p.ReadPtr(ftext);
            if (data == 0 || !p.TryRead(data, 0x80, out var b))
                return 0;
            for (int i = 8; i < 0x80; i += 8)
            {
                long q = BitConverter.ToInt64(b, i);
                if (q < 0x10000)
                    continue;
                if (!string.IsNullOrEmpty(FString(q)))
                    return q;
            }
            return 0;
        }

        /// <summary>The string the game itself makes of an FText (string tables, translations), through a game-thread call.</summary>
        public string Shown(long ftext)
        {
            Call(Default(FindClass("KismetTextLibrary")), "Conv_TextToString", p.Read(ftext, 24));
            var r = LastReturn;
            long at = BitConverter.ToInt64(r, 0);
            int n = BitConverter.ToInt32(r, 8);
            return n > 1 && n < 4096 ? Encoding.Unicode.GetString(p.Read(at, (n - 1) * 2)) : "";
        }

        // ---- the local player ----
        long engine;
        /// <summary>The game engine object (GEngine).</summary>
        public long Engine()
        {
            if (engine != 0 && p.TryRead(engine + ObjClass, 8, out _) && NameOf(ClassOf(engine))?.Contains("Engine") == true)
                return engine;
            return engine = Instances(FindClass("Engine"), 4).FirstOrDefault(o => NameOf(o)?.StartsWith("Default__") == false);
        }
        /// <summary>The world being played: GEngine.GameViewport.World.</summary>
        public long World() => Obj(Obj(Engine(), "GameViewport"), "World");
        /// <summary>The first local player's controller, or 0 on a loading screen.</summary>
        public long Controller()
        {
            var gi = Obj(World(), "OwningGameInstance");
            var arr = At(gi, "LocalPlayers");
            if (p.I32(arr + 8) <= 0)
                return 0;
            return Obj(p.ReadPtr(p.ReadPtr(arr)), "PlayerController");
        }
        /// <summary>The pawn the local player controls, or 0.</summary>
        public long Pawn()
        {
            var pc = Controller();
            return pc == 0 ? 0 : Obj(pc, "Pawn");
        }

        // ---- calling the game's functions (UFunctions) on the game thread ----
        long processEvent; GameThread thread; long parms;
        public int ProcessEventIndex = -1;
        readonly object callGate = new object();

        /// <summary>
        /// UObject::ProcessEvent: among the UObject vtable entries whose code tests a flag word for FUNC_Native (400h), the
        /// one the game calls all the time with a UFunction as its second argument (each candidate is hooked for a moment).
        /// </summary>
        public long ProcessEvent()
        {
            if (processEvent != 0)
                return processEvent;
            foreach (var (i, fn) in ProcessEventCandidates())
            {
                GameThread t;
                try
                {
                    t = new GameThread(p, fn);
                }
                catch (NotSupportedException e) { Log.Write($"runner {i} at {fn:X}: {e.Message}"); continue; }
                for (int w = 0; w < 250 && t.Seen < 20; w++)
                    System.Threading.Thread.Sleep(20); // a background game can run at a few frames a second
                var arg = t.LastSecondArg;
                var kind = t.Seen > 0 && arg > 0x10000 && p.TryRead(arg + ObjClass, 8, out _) ? NameOf(ClassOf(arg)) : null;
                if (kind != null && kind.EndsWith("Function"))
                {
                    ProcessEventIndex = i;
                    thread = t;
                    return processEvent = fn;
                }
                Log.Write($"runner {i} at {fn:X}: seen {t.Seen}, last with {arg:X} {kind}");
                t.Remove();
            }
            return 0;
        }

        /// <summary>Where a jmp stub leads (protected exes put one in every vtable slot).</summary>
        long Follow(long fn)
        {
            for (int n = 0; n < 4 && p.TryRead(fn, 5, out var h) && h[0] == 0xE9; n++)
                fn += 5 + BitConverter.ToInt32(h, 1);
            return fn;
        }

        public IEnumerable<(int, long)> ProcessEventCandidates()
        {
            long vt = p.ReadPtr(FindClass("Object"));
            int callspace = -1;
            for (int i = 0; i < 0x120; i++)
            {
                long fn = Follow(p.ReadPtr(vt + i * 8));
                if (!p.IsCode(fn) || !p.TryRead(fn, 0x600, out var code))
                    continue;
                bool native = false;
                for (int j = 0; j + 8 <= code.Length && !native; j++)
                {
                    if (code[j] != 0xF7 && code[j] != 0xF6)
                        continue;
                    int mod = code[j + 1] >> 6, reg = (code[j + 1] >> 3) & 7;
                    if (reg != 0 || mod == 0 || mod == 3)
                        continue;
                    int at = j + 2 + ((code[j + 1] & 7) == 4 ? 1 : 0) + (mod == 1 ? 1 : 4);
                    if (code[j] == 0xF7 && at + 4 <= code.Length && BitConverter.ToInt32(code, at) == 0x400)
                        native = true;
                    if (j < 0x20 && code[j] == 0xF7 && at + 4 <= code.Length && BitConverter.ToInt32(code, at) == 0x2000 && callspace < 0)
                        callspace = i; // GetFunctionCallspace: FUNC_Static first
                }
                if (native)
                    yield return (i, fn);
            }
            // a protected ProcessEvent whose native test was rewritten: it sits just before GetFunctionCallspace (4.18-4.22)
            if (callspace > 0)
                yield return (callspace - 1, Follow(p.ReadPtr(vt + (callspace - 1) * 8)));
        }

        /// <summary>Runs a native function (up to 4 register arguments) on the game thread; returns rax.</summary>
        public long Run(long fn, params long[] args)
        {
            lock (callGate)
            {
                if (thread == null && ProcessEvent() == 0)
                    throw new NotSupportedException("ProcessEvent not found");
                return thread.Run(fn, args);
            }
        }

        /// <summary>The raw bytes the last Call returned (a struct return comes back whole here).</summary>
        public byte[] LastReturn;

        /// <summary>Calls obj.Function(args) the way Blueprints do (ProcessEvent), on the game thread; returns the return value, if any, as a double.</summary>
        public double Call(long obj, string function, params object[] args)
        {
            if (obj == 0)
                throw new BadAddress(0);
            long fn = Function(ClassOf(obj), function);
            if (fn == 0)
                throw new MissingMethodException(NameOf(ClassOf(obj)), function);
            lock (callGate)
            {
                if (thread == null && ProcessEvent() == 0)
                    throw new NotSupportedException("ProcessEvent not found");
                if (parms == 0)
                    parms = p.Alloc(0x1000);
                var fields = Fields(fn).Select(f => (f, flags: p.ReadPtr(f + PropBase + 8), off: p.I32(f + PropOffsetOff), size: p.I32(f + PropBase + 4), type: FieldType(f))).Where(x => (x.flags & 0x80) != 0).ToList();
                int total = fields.Count == 0 ? 0 : fields.Max(x => x.off + x.size);
                if (total > 0x1000)
                    throw new NotSupportedException(function + "'s parameters are too big");
                var buf = new byte[Math.Max(total, 8)];
                var inputs = fields.Where(x => (x.flags & 0x400) == 0).ToList();
                if (args.Length > inputs.Count)
                    throw new ArgumentException($"{function} takes {inputs.Count} arguments");
                for (int i = 0; i < args.Length; i++)
                    Put(buf, inputs[i].off, inputs[i].type, inputs[i].f, args[i]);
                p.Write(parms, buf);
                try
                {
                    thread.Run(processEvent, obj, fn, parms);
                }
                catch (TimeoutException e) { throw new TimeoutException($"{function}: {e.Message}"); }
                var ret = fields.FirstOrDefault(x => (x.flags & 0x400) != 0);
                if (ret.f == 0)
                    ret = fields.FirstOrDefault(x => (x.flags & 0x100) != 0); // no return value: the first out parameter
                if (ret.f == 0)
                    return 0;
                var r = LastReturn = p.Read(parms + ret.off, Math.Max(ret.size, 1));
                switch (ret.type)
                {
                    case "DoubleProperty":
                        return BitConverter.ToDouble(r, 0);
                    case "FloatProperty":
                        return BitConverter.ToSingle(r, 0);
                    case "IntProperty":
                        return BitConverter.ToInt32(r, 0);
                    case "Int64Property":
                    case "ObjectProperty":
                        return BitConverter.ToInt64(r, 0);
                    case "BoolProperty":
                        return (r[0] & p.U8(ret.f + PropInnerOff + 2)) != 0 ? 1 : 0;
                    default:
                        return r[0];
                }
            }
        }

        /// <summary>Calls a function with values already in the game's own form, and gives back everything the call left behind.</summary>
        public byte[] Send(long obj, long fn, object[] args)
        {
            lock (callGate)
            {
                if (thread == null && ProcessEvent() == 0)
                    throw new NotSupportedException("PCEngine couldn't find where this game runs its functions, or the game stood still. Try again while it's being played.");
                if (parms == 0)
                    parms = p.Alloc(0x1000);
                var vs = Values(fn);
                int total = vs.Count == 0 ? 8 : vs.Max(x => x.off + x.size);
                if (total > 0x1000)
                    throw new NotSupportedException("This function's values are too big.");
                var buf = new byte[total];
                var ins = vs.Where(x => (x.flags & 0x400) == 0).ToList();
                for (int i = 0; i < args.Length; i++)
                    if (args[i] == null)
                        continue;
                    else if (args[i] is byte[] b)
                        Array.Copy(b, 0, buf, ins[i].off, Math.Min(b.Length, ins[i].size));
                    else
                        Put(buf, ins[i].off, ins[i].type == "ObjectPtrProperty" ? "ObjectProperty" : ins[i].type, ins[i].f, args[i]);
                p.Write(parms, buf);
                thread.Run(processEvent, obj, fn, parms);
                return p.Read(parms, total);
            }
        }

        void Put(byte[] buf, int off, string type, long f, object v)
        {
            byte[] b;
            switch (type)
            {
                case "DoubleProperty":
                    b = BitConverter.GetBytes(Convert.ToDouble(v));
                    break;
                case "FloatProperty":
                    b = BitConverter.GetBytes(Convert.ToSingle(v));
                    break;
                case "IntProperty":
                    b = BitConverter.GetBytes(Convert.ToInt32(v));
                    break;
                case "Int64Property":
                case "ObjectProperty":
                case "ClassProperty":
                    b = BitConverter.GetBytes(Convert.ToInt64(v));
                    break;
                case "BoolProperty":
                    if (Convert.ToBoolean(v))
                        buf[off + p.U8(f + PropInnerOff + 1)] |= p.U8(f + PropInnerOff + 2);
                    return;
                case "ByteProperty":
                case "EnumProperty":
                    b = new[] { Convert.ToByte(v) };
                    break;
                default:
                    b = v as byte[] ?? throw new NotSupportedException($"a {type} argument");
                    break;
            }
            Array.Copy(b, 0, buf, off, b.Length);
        }

        /// <summary>
        /// The C++ function a native UFunction's exec thunk ends by calling, and how the thunk adjusts the object pointer
        /// for it (lea rcx,[reg+disp] for a function of a second base class), or (0, 0).
        /// </summary>
        public (long code, int thisAdjust) Native(long cls, string function)
        {
            var fn = Function(cls, function);
            if (fn == 0)
                return (0, 0);
            long thunk = 0;
            for (int o = 0xB0; o < 0x140 && thunk == 0; o += 8)
            {
                var v = p.ReadPtr(fn + o);
                if (p.IsCode(v))
                    thunk = v;
            }
            if (thunk == 0 || !p.TryRead(thunk, 0x400, out var c))
                return (0, 0);
            long last = 0;
            int adjust = 0, adjustAt = -1, virt = -1;
            for (int i = 0; i + 5 <= c.Length; i++)
            {
                if (c[i] == 0xC3 && i > 0 && (c[i - 1] == 0x5D || c[i - 1] == 0x5E || c[i - 1] == 0x5F || c[i - 1] == 0x5B))
                    break; // pop; ret: the thunk's end
                if (c[i] == 0x48 && c[i + 1] == 0x8D && (c[i + 2] & 0xF8) == 0x88 && (c[i + 2] & 7) != 4 && i + 7 <= c.Length)
                {
                    adjust = BitConverter.ToInt32(c, i + 3);
                    adjustAt = i;
                } // lea rcx,[reg+disp32]
                if (c[i] == 0xE8)
                {
                    last = thunk + i + 5 + BitConverter.ToInt32(c, i + 1);
                    if (adjustAt < i - 40)
                        adjust = 0;
                    virt = -1;
                }
                if (c[i] == 0xFF && c[i + 1] == 0x90)
                    virt = BitConverter.ToInt32(c, i + 2); // call [rax+disp32]: a virtual function, called last
            }
            if (virt > 0 && virt < 0x4000)
            {
                long vt = p.ReadPtr(Default(cls)), v = vt == 0 ? 0 : p.ReadPtr(vt + virt);
                if (p.IsCode(v))
                    return (v, 0);
            }
            return p.IsCode(last) ? (last, adjust) : (0, 0);
        }

        readonly System.Collections.Concurrent.ConcurrentDictionary<(long, string), long> functions = new();
        /// <summary>A UFunction of the class or its supers, or 0.</summary>
        public long Function(long cls, string name)
        {
            if (functions.TryGetValue((cls, name), out var r))
                return r;
            for (long c = cls; c != 0 && r == 0; c = SuperOf(c))
                for (long fn = p.ReadPtr(c + ChildrenOff); fn != 0 && r == 0; fn = p.ReadPtr(fn + UFieldNext))
                    if (NameOf(fn) == name)
                        r = fn;
            return functions[(cls, name)] = r;
        }

        /// <summary>Every class and struct whose package name contains the filter, with its properties (PCEngine.exe --udump).</summary>
        public int Dump(string file, string filter)
        {
            Index(true);
            var w = new StringBuilder();
            int n = 0;
            foreach (var e in index)
            {
                if ((e.Flags & 0x10) != 0)
                    continue;
                var kind = NameOf(e.Cls);
                if (kind == "Enum" || kind == "UserDefinedEnum")
                {
                    var epkg = Package(e.Obj) ?? "";
                    if (filter != null && epkg.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    byte[] en = null;
                    int cnt = 0; // UEnum::Names: TArray<TPair<FName, int64>> a little after the UField (its place varies by version)
                    for (int o = 0x30; o <= 0x60 && en == null; o += 8)
                    {
                        cnt = p.I32(e.Obj + o + 8);
                        long data = p.ReadPtr(e.Obj + o);
                        if (cnt > 0 && cnt <= 4096 && data > 0x10000 && p.TryRead(data, cnt * 0x10, out var b) && BitConverter.ToInt64(b, 8) >= 0 && BitConverter.ToInt64(b, 8) < 0x10000 && SafeName(BitConverter.ToInt32(b, 0)).Length > 0)
                            en = b;
                    }
                    if (en == null)
                        continue;
                    w.AppendLine($"enum {Name(e.Name)}   [{epkg}]");
                    for (int k = 0; k < cnt; k++)
                        w.AppendLine($"  {SafeName(BitConverter.ToInt32(en, k * 0x10))} = {BitConverter.ToInt64(en, k * 0x10 + 8)}");
                    continue;
                }
                if (!IsClassKind(kind))
                    continue;
                var pkg = Package(e.Obj) ?? "";
                if (filter != null && pkg.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                var sup = SuperOf(e.Obj);
                w.AppendLine($"class {Name(e.Name)} : {(sup == 0 ? "" : NameOf(sup))}   [{pkg}]");
                foreach (var f in Fields(e.Obj))
                {
                    var t = FieldType(f);
                    var inner = TypeDetail(f, t);
                    var bit = t == "BoolProperty" ? $" mask {p.U8(f + PropInnerOff + 2):X2}" : "";
                    w.AppendLine($"  {t}{inner} {FieldName(f)} @0x{p.I32(f + PropOffsetOff) + (t == "BoolProperty" ? p.U8(f + PropInnerOff + 1) : 0):X}{bit}");
                }
                for (long fn = p.ReadPtr(e.Obj + ChildrenOff); fn > 0x10000; fn = p.TryRead(fn + UFieldNext, 8, out var nx) ? BitConverter.ToInt64(nx, 0) : 0)
                    if (NameOf(ClassOf(fn)).EndsWith("Function"))
                    {
                        var ps = Fields(fn).Where(f => (p.ReadPtr(f + PropBase + 8) & 0x80) != 0).ToList();
                        var ret = ps.FirstOrDefault(f => (p.ReadPtr(f + PropBase + 8) & 0x400) != 0);
                        var args = string.Join(", ", ps.Where(f => f != ret).Select(f => $"{FieldType(f)}{TypeDetail(f, FieldType(f))} {FieldName(f)}"));
                        w.AppendLine($"  fn {NameOf(fn)}({args}){(ret != 0 ? " -> " + FieldType(ret) + TypeDetail(ret, FieldType(ret)) : "")}");
                    }
                n++;
            }
            File.WriteAllText(file, w.ToString());
            return n;
        }

        string TypeDetail(long f, string t)
        {
            if (t == "ObjectProperty" || t == "StructProperty" || t == "ClassProperty" || t == "WeakObjectProperty" || t == "SoftObjectProperty")
                return " " + NameOf(p.ReadPtr(f + PropInnerOff));
            if (t == "ArrayProperty")
            {
                long e = Legacy ? p.ReadPtr(f + PropInnerOff) : 0; // FArrayProperty's Inner: the pointer just past the FProperty part whose owner is this property
                for (int o = PropInnerOff; o <= PropInnerOff + 0x10 && e == 0 && !Legacy; o += 8)
                {
                    var c = p.ReadPtr(f + o);
                    if (c > 0x10000 && p.TryRead(c + 0x10, 8, out var ow) && (BitConverter.ToInt64(ow, 0) & ~7L) == f)
                        e = c;
                }
                if (e == 0)
                    return "";
                var et = FieldType(e);
                return $"<{et}{TypeDetail(e, et)}>";
            }
            return "";
        }

        public string Describe() => Legacy ? $"legacy (UE4 < 4.23): GNames at {gnames:X} (name +{entryName:X}), objects {(flat != 0 ? $"flat at {flat:X} ({flatNum})" : $"in {chunks.Length} chunks")}, item {itemSize:X}h/+{objOff:X}, {index?.Count} live, super @{SuperOff:X}, children @{ChildrenOff:X}, prop base {PropBase:X}" : $"names at {blocks:X}, objects in {chunks.Length} chunks {(table != 0 ? $"(table at {table:X})" : "(found by scanning)")}, item {itemSize:X}h with the object at +{objOff:X}, {index?.Count} live, super @{SuperOff:X}, props @{ChildPropsOff:X}, field next/name @{FieldNextOff:X}/{FieldNameOff:X}";
    }

    /// <summary>
    /// Runs one queued call at the start of ProcessEvent, on the game's main thread only. The stub takes the queued call
    /// with an atomic exchange before running it, so the ProcessEvent calls it makes itself pass straight through.
    /// </summary>
    public class GameThread
    {
        readonly Proc p; readonly long data; readonly object gate = new object();
        // data: +0 fn, +8 args[4], +28 result, +30 calls done, +38 first argument, +40 calls seen, +58 game thread id
        // anyThread: for a function only one thread ever calls, when that isn't the process's first one
        public GameThread(Proc p, long code, bool anyThread = false)
        {
            this.p = p;
            var head = p.Read(code, 32);
            int len = 0;
            bool far = true; // a 12-byte jump that reaches any address, or, when those instructions can't be moved, 5 bytes and a stub nearby
            while (len < 12)
            {
                int n = MainThread.InsnLen(head, len);
                if (n <= 0)
                {
                    if (len < 5)
                        throw new NotSupportedException($"can't move the instruction at {code + len:X}");
                    far = false;
                    break;
                }
                len += n;
            }
            int main = p.Process.Threads.Cast<System.Diagnostics.ProcessThread>().OrderBy(t => { try { return t.StartTime; } catch { return DateTime.MaxValue; } }).First().Id;
            var hook = new Hook(p, code, len, d =>
            {
                p.Write(d, new byte[0x60]);
                p.Write(d + 0x58, main);
                var call = new Asm()
                    .Raw(0x51, 0x52, 0x41, 0x50, 0x41, 0x51)                       // push rcx,rdx,r8,r9
                    .Raw(0x48, 0x83, 0xEC, 0x68)                                   // sub rsp,68h (shadow space, xmm0-3, aligned)
                    .Raw(0x0F, 0x11, 0x44, 0x24, 0x20, 0x0F, 0x11, 0x4C, 0x24, 0x30, 0x0F, 0x11, 0x54, 0x24, 0x40, 0x0F, 0x11, 0x5C, 0x24, 0x50) // save the hooked function's float arguments
                    .Raw(0x49, 0x89, 0xC3)                                         // mov r11,rax
                    .Raw(0x49, 0x8B, 0x4A, 0x08, 0x49, 0x8B, 0x52, 0x10, 0x4D, 0x8B, 0x42, 0x18, 0x4D, 0x8B, 0x4A, 0x20) // rcx,rdx,r8,r9 = args
                    .Raw(0x41, 0xFF, 0xD3)                                         // call r11
                    .Raw(0x49, 0xBA).Q(d)                                          // mov r10,data
                    .Raw(0x49, 0x89, 0x42, 0x28)                                   // result = rax
                    .Raw(0xF0, 0x49, 0xFF, 0x42, 0x30)                             // lock inc [done]
                    .Raw(0x0F, 0x10, 0x44, 0x24, 0x20, 0x0F, 0x10, 0x4C, 0x24, 0x30, 0x0F, 0x10, 0x54, 0x24, 0x40, 0x0F, 0x10, 0x5C, 0x24, 0x50)
                    .Raw(0x48, 0x83, 0xC4, 0x68, 0x41, 0x59, 0x41, 0x58, 0x5A, 0x59); // add rsp,68h; pop
                var take = new Asm()
                    .Raw(0x49, 0x89, 0x4A, 0x38)                                   // [data+38h] = rcx (the hooked call's first argument)
                    .Raw(0x31, 0xC0)                                               // xor eax,eax
                    .Raw(0x49, 0x87, 0x02)                                         // xchg rax,[r10] (take the queued call)
                    .Raw(0x48, 0x85, 0xC0)                                         // test rax,rax
                    .Raw(0x0F, 0x84).D(call.Length);                               // jz past the call
                var a = new Asm()
                    .Raw(0x48, 0xB8).Q(d + 0x40).Raw(0xF0, 0x48, 0xFF, 0x00)       // lock inc [seen]
                    .Raw(0x49, 0xBA).Q(d)                                          // mov r10,data
                    .Raw(0x49, 0x89, 0x52, 0x50)                                   // [data+50h] = rdx (the last call's second argument)
                    .Raw(0x65, 0x8B, 0x04, 0x25, 0x48, 0, 0, 0)                     // mov eax,gs:[48h] (this thread's id)
                    .Raw(0x41, 0x3B, 0x42, 0x58)                                   // cmp eax,[r10+58h]
                    .Raw(0x0F, 0x85).D(anyThread ? 0 : take.Length + call.Length)  // jne: not the game thread
                    .Raw(take.Bytes(0)).Raw(call.Bytes(0));
                return a;
            }, far: far);
            data = hook.Data;
            this.hook = hook;
            hook.Apply();
            p.OnRelease(() => System.Threading.Thread.Sleep(100));
        }
        readonly Hook hook;
        public void Remove()
        {
            hook.Undo();
            System.Threading.Thread.Sleep(100);
        }
        public long Seen => p.ReadPtr(data + 0x40);
        /// <summary>Where the hooked function's first argument is kept while a queued call runs.</summary>
        public long FirstArg => data + 0x38;
        public long LastSecondArg => p.ReadPtr(data + 0x50);

        public long Run(long fn, params long[] args)
        {
            lock (gate)
            {
                var done = p.ReadPtr(data + 0x30);
                for (int i = 0; i < 4; i++)
                    p.Write(data + 8 + i * 8, i < args.Length ? args[i] : 0L);
                p.Write(data, fn);
                var until = Environment.TickCount + 10000; // some games stall for seconds in the background
                while (p.ReadPtr(data + 0x30) == done)
                {
                    if (Environment.TickCount > until)
                    {
                        p.Write(data, 0L);
                        System.Threading.Thread.Sleep(50);
                        if (p.ReadPtr(data + 0x30) == done)
                            throw new TimeoutException($"the game thread didn't run the call (loading?); the hook saw {Seen} calls, game thread {p.I32(data + 0x58)}");
                        break;
                    }
                    System.Threading.Thread.Sleep(2);
                }
                return p.ReadPtr(data + 0x28);
            }
        }
    }
}
