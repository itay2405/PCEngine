using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// Calls into .NET games. The runtime can be asked, by its own functions for programs that host it, to load a file and run a function of it:
    /// that small file (tools/NetCall) makes the call the way C# itself does, so the game's errors come back as words. It stays loaded until the game ends.
    /// </summary>
    public sealed partial class NetView
    {
        long talk, entry, host, path, door; readonly object calling = new();
        static byte[] Wide(string s) => Encoding.Unicode.GetBytes(s + "\0"); static byte[] Thin(string s) => Encoding.ASCII.GetBytes(s + "\0");
        static void Ok(long result, string what)
        {
            if ((int)result < 0)
                throw new NotSupportedException($"This game's .NET doesn't let PCEngine in ({what}, {(int)result:X8}).");
        }

        /// <summary>One question to the helper in the game; the words after its first character, or an exception that says why not.</summary>
        string Inside(params string[] q) => Inside(false, q);
        /// <summary>window: on the thread of the game's window, if it has one. Whatever touches the game's things has to come from there.</summary>
        string Inside(bool window, params string[] q)
        {
            lock (calling)
            {
                if (talk == 0)
                    talk = p.Alloc(0x4000);
                var b = Wide(string.Join("\u0001", q));
                if (b.Length > 0x3000)
                    throw new NotSupportedException("That's too much for one call.");
                if (entry == 0 && host == 0)
                    Enter();
                if (window && door == 0)
                    door = entry != 0 ? entry : long.Parse(Inside("door"), CultureInfo.InvariantCulture);
                p.Write(talk, b);
                if (window && NativeCall.OnWindow(p, door, talk, 0x4000))
                {
                }
                else if (host != 0)
                {
                    p.Write(path + 0x800, Wide(talk.ToString(CultureInfo.InvariantCulture)));
                    Ok(p.Call(Ptr(Ptr(host) + 11 * p.PtrSize), host, path, path + 0x600, path + 0x700, path + 0x800, path + 0x900), "run");
                }
                else
                    Ok(p.Call(entry, talk, 0x4000), "run"); // ICLRRuntimeHost::ExecuteInDefaultAppDomain
                var said = Encoding.Unicode.GetString(p.Read(talk, 0x4000));
                said = said[..Math.Max(1, said.IndexOf('\0'))];
                return said[0] switch
                {
                    '+' => said[1..],
                    '!' => throw new InvalidOperationException("The game answered with an error: " + said[1..]),
                    _ => throw new NotSupportedException(said[1..])
                };
            }
        }
        void Enter()
        {
            var file = Path.Combine(AppContext.BaseDirectory, "net", "call", "NetCall.dll");
            if (!File.Exists(file))
                throw new NotSupportedException("PCEngine's .NET caller is missing from its folder.");
            if (file.Length > 700)
                throw new NotSupportedException("PCEngine's folder has too long a name for this.");
            if (path == 0)
                path = p.Alloc(0x1000);
            p.Write(path, Wide(file));
            long o = path + 0x900, id = path + 0x980;
            long Out(string what, long fn, params long[] a)
            {
                p.WritePtr(o, 0);
                Ok(p.Call(fn, a), what);
                return Ptr(o) is var v and not 0 ? v : throw new NotSupportedException($"This game's .NET doesn't let PCEngine in ({what}).");
            }
            void Ids(string a, string b)
            {
                p.Write(id, new Guid(a).ToByteArray());
                p.Write(id + 16, new Guid(b).ToByteArray());
            }
            long Of(long com, int number) => Ptr(Ptr(com) + number * p.PtrSize);
            if (Moves)
            {
                if (Packed(p))
                    throw new NotSupportedException("This game is packed as one file, and .NET closes the door for calls from outside in those. Reading, changing values and changing its code work.");
                var clr = p.Mod("coreclr.dll");
                long get = p.Export(clr, "GetCLRRuntimeHost"), make = p.Export(clr, "coreclr_create_delegate");
                if (get == 0 || make == 0)
                    throw new NotSupportedException("This game's .NET is too old or too changed for calls.");
                Ids("64F6D366-D7C2-4F1F-B4B2-E8160CAC43AF", "64F6D366-D7C2-4F1F-B4B2-E8160CAC43AF");
                long at = Out("host", get, id, o);
                p.Write(path + 0xA00, Thin("System.Private.CoreLib"));
                p.Write(path + 0xA40, Thin("Internal.Runtime.InteropServices.ComponentActivator"));
                p.Write(path + 0xAC0, Thin("LoadAssemblyAndGetFunctionPointer"));
                p.Write(path + 0x600, Wide("PCEngine.NetCall, NetCall"));
                p.Write(path + 0x700, Wide("New"));
                long load = Out("loader", make, at, 1, path + 0xA00, path + 0xA40, path + 0xAC0, o);
                entry = Out("file", load, path, path + 0x600, path + 0x700, 0, 0, o);
            }
            else
            {
                long make = p.Mod("mscoree.dll") is { } m ? p.Export(m, "CLRCreateInstance") : 0;
                if (make == 0)
                    throw new NotSupportedException("This game's .NET is too old for calls.");
                Ids("9280188D-0E8E-4867-B30C-7FA83884E8DE", "D332DB9E-B9B3-4125-8207-A14884F53216");
                long meta = Out("start", make, id, id + 16, o);
                p.Write(path + 0xA00, Wide("v4.0.30319"));
                p.Write(id, new Guid("BD39D1D2-BA2F-486A-89B0-B4B0CB466891").ToByteArray());
                long info = Out("version", Of(meta, 3), meta, path + 0xA00, id, o);
                Ids("90F1A06E-7712-4762-86B5-7A5EBA6BDB02", "90F1A06C-7712-4762-86B5-7A5EBA6BDB02");
                p.Write(path + 0x600, Wide("PCEngine.NetCall"));
                p.Write(path + 0x700, Wide("Old"));
                host = Out("host", Of(info, 9), info, id, id + 16, o); // ICLRMetaHost::GetRuntime, ICLRRuntimeInfo::GetInterface
            }
        }

        string[] Named(GameMethod m)
        {
            var r = Ask("token " + m.Id)[0];
            return new[] { m.Id.ToString(CultureInfo.InvariantCulture), r[0], r[1] };
        }
        string Class(long at, string what) => ClassAt(at) is var c and not 0 ? $"{at}\u0001{Ptr(at)}" : throw new NotSupportedException($"There is no object at {at:X} for {what}. .NET moves objects around: find it again.");
        /// <summary>Has .NET compile a function the game hasn't used yet, so it can be read and hooked.</summary>
        bool Make(GameMethod m)
        {
            try
            {
                Inside(Named(m).Prepend("make").ToArray());
                return true;
            }
            catch (Exception e) when (e is NotSupportedException or InvalidOperationException or TimeoutException or BadAddress or System.ComponentModel.Win32Exception) { Log.Write(".NET, compiling " + m.Owner + "." + m.Name + ": " + e.Message); return false; }
        }

        public string Invoke(GameMethod m, long self, IReadOnlyList<string> given)
        {
            if (m.Generic)
                throw new NotSupportedException("A generic function needs its types filled in first; pick one that isn't.");
            if (m.Abstract)
                throw new NotSupportedException("This one has no code of its own. Pick the class that fills it in.");
            if (!m.Static && self == 0)
                throw new NotSupportedException("This function works on an object: choose one first.");
            if (given.Count != m.Takes.Count)
                throw new NotSupportedException($"This function takes {GameMethod.Count(m.Takes.Count)}.");
            var q = new List<string> { "call" };
            q.AddRange(Named(m));
            q.AddRange(m.Static ? new[] { "0", "0" } : Class(Now(self), m.Name).Split('\u0001'));
            for (int i = 0; i < given.Count; i++)
            {
                var (name, type, kind) = m.Takes[i];
                var t = given[i].Trim();
                q.Add(kind == Kind.Pointer && type is not ("System.String" or "System.IntPtr") && t is not ("null" or "0" or "") && !type.EndsWith("&") ? long.TryParse(t.StartsWith("0x") ? t[2..] : t, NumberStyles.HexNumber, null, out var at) ? Class(Now(at), name).Replace('\u0001', ':') : throw new NotSupportedException($"{name} is an object: give its address, or null.") : given[i]);
            }
            var back = Inside(true, q.ToArray());
            if (!back.StartsWith('@'))
                return back;
            var w = back[1..].Split('@');
            follows[Convert.ToInt64(w[0], 16)] = Convert.ToInt64(w[1], 16);
            return w[0];
        }

        /// <summary>Where objects are now that .NET may have moved since their address was told: by that address, a place in the game that always holds the new one.</summary>
        readonly System.Collections.Concurrent.ConcurrentDictionary<long, long> follows = new();
        long Now(long at) => follows.TryGetValue(at, out var slot) && Ptr(slot) is var now and not 0 && now != at && !Real(at) ? now : at;
        /// <summary>Whether an object lies there. What was left behind where one used to be looks the same.</summary>
        bool Real(long at) => ClassAt(at) is var k and not 0 && Instances(k, int.MaxValue).Contains(at);
        /// <summary>A place that holds the address of this object for as long as it lives, wherever .NET moves it. 0 when the game doesn't let PCEngine in. Looks through all objects, so not for the window's thread.</summary>
        public long Follow(long at)
        {
            foreach (var slot in follows.Values)
                if (Ptr(slot) == at)
                    return slot;
            if (!Real(at))
                return 0;
            try
            {
                return follows[at] = long.Parse(Inside("follow", at.ToString(CultureInfo.InvariantCulture), Ptr(at).ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
            }
            catch (Exception e) when (e is NotSupportedException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception) { Log.Write(".NET, following an object: " + e.Message); return 0; }
        }
        /// <summary>The object's address now. 0 when it is gone, the same when nobody asked to follow it.</summary>
        public long Moved(long at) => follows.TryGetValue(at, out var slot) ? Ptr(slot) : at;
    }
}
