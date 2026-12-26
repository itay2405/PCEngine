using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace PCEngine
{
    /// <summary>
    /// Godot 4.1 and newer. The engine lists its extension functions by name in the exe (lea rdx,name; ... lea rdx,function), and every game
    /// carries the GDScript compiler. A small node made of GDScript text answers questions on the game's main thread. Nothing is patched, and the node leaves with PCEngine.
    /// </summary>
    public class Godot
    {
        const int TString = 4, TObject = 24, Room = 1 << 16, Out = 1 << 22;
        const string Bridge = @"extends Node
var every := {}
var mem := {}
var _made := {}
var _queue := []
var _lock := Mutex.new()
func _init():
	process_mode = Node.PROCESS_MODE_ALWAYS
	process_priority = 1000
	Engine.get_main_loop().root.add_child.call_deferred(self)
func ask(code: String) -> String:
	var item := {code = code, state = 0, answer = ''}
	_lock.lock()
	_queue.append(item)
	_lock.unlock()
	for i in 2500:
		if item.state == 2: return item.answer
		OS.delay_msec(2)
	_lock.lock()
	if item.state == 0: _queue.erase(item)
	_lock.unlock()
	return 'busy'
func _process(delta):
	while true:
		_lock.lock()
		var item = _queue.pop_front()
		if item != null: item.state = 1
		_lock.unlock()
		if item == null: break
		item.answer = _run(item.code)
		item.state = 2
	for k in every.keys(): every[k].call(delta)
func _run(code: String) -> String:
	if not _made.has(code):
		var s := GDScript.new()
		s.source_code = 'extends RefCounted\nvar bridge\nvar tree\nfunc run():\n\t' + code.replace('\n', '\n\t') + '\n'
		if s.reload() != OK: return 'wrong'
		var o = s.new()
		o.bridge = self
		o.tree = get_tree()
		if _made.size() > 100: _made.clear()
		_made[code] = o
	return 'ok ' + str(_made[code].run())
func leave():
	every.clear()
	queue_free()
";
        protected readonly Proc p; readonly Dictionary<string, long> fn; readonly long mem, node, ask, fromString, toString, freeString; long makeName; int names; readonly object gate = new();
        /// <summary>For Godot 3, which reaches the game in its own way.</summary>
        protected Godot(Proc p)
        {
            this.p = p;
        }
        public static Godot For(Proc p)
        {
            var f = Functions(p, "variant_call", "variant_destroy", "classdb_construct_object", "classdb_construct_object2", "string_name_new_with_utf8_chars", "string_new_with_utf8_chars_and_len", "string_to_utf8_chars", "get_variant_from_type_constructor", "get_variant_to_type_constructor", "variant_get_ptr_destructor", "object_get_instance_from_id", "variant_get_ptr_constructor");
            return f == null ? Godot3.For(p) : new Godot(p, f);
        }

        /// <summary>The engine's extension functions by name (missing names left out), or null when this isn't Godot 4.1 or newer.</summary>
        static Dictionary<string, long> Functions(Proc p, params string[] names)
        {
            var m = p.Main;
            if (m == null)
                return null;
            int pe = p.I32(m.Base + 0x3C), count = BitConverter.ToUInt16(p.Read(m.Base + pe + 6, 2), 0), sections = pe + 24 + BitConverter.ToUInt16(p.Read(m.Base + pe + 20, 2), 0);
            byte[] text = null;
            int textRva = 0;
            var data = new List<(int rva, byte[] b)>();
            byte[] All(int rva, int size)
            {
                var b = new byte[size];
                for (int o = 0; o < size; o += 1 << 20)
                {
                    int n = Math.Min(1 << 20, size - o);
                    if (p.TryRead(m.Base + rva + o, n, out var part))
                        part.CopyTo(b, o);
                }
                return b;
            }
            for (int i = 0; i < count; i++)
            {
                var h = p.Read(m.Base + sections + i * 40, 40);
                int rva = BitConverter.ToInt32(h, 12), size = Math.Min(BitConverter.ToInt32(h, 8), BitConverter.ToInt32(h, 16));
                uint flags = BitConverter.ToUInt32(h, 36);
                if (size <= 0)
                    continue;
                if ((flags & 0x20000000) != 0)
                {
                    if (text == null)
                    {
                        text = All(rva, size);
                        textRva = rva;
                    }
                }
                else if ((flags & 0x80000000) == 0)
                    data.Add((rva, All(rva, size))); // read-only data: where the names are
            }
            if (text == null)
                return null;
            int Where(string name)
            {
                var want = Encoding.ASCII.GetBytes("\0" + name + "\0");
                foreach (var (rva, b) in data)
                {
                    int at = b.AsSpan().IndexOf(want);
                    if (at >= 0)
                        return rva + at + 1;
                }
                return 0;
            }
            var found = new Dictionary<string, long>();
            int near = -1;
            foreach (var name in names)
            {
                int s = Where(name);
                if (s == 0)
                {
                    if (near < 0)
                        return null;
                    continue;
                }
                for (int i = near < 0 ? 0 : Math.Max(0, near - 0x8000), end = near < 0 ? text.Length - 64 : Math.Min(text.Length - 64, near + 0x8000); i < end && !found.ContainsKey(name); i++)
                {
                    if (text[i] != 0x48 || text[i + 1] != 0x8D || text[i + 2] != 0x15 || textRva + i + 7 + BitConverter.ToInt32(text, i + 3) != s)
                        continue;
                    for (int j = i + 7; j < i + 48; j++)
                        if (text[j] == 0x48 && text[j + 1] == 0x8D && text[j + 2] == 0x15)
                        {
                            int t = textRva + j + 7 + BitConverter.ToInt32(text, j + 3);
                            if (t > textRva && t < textRva + text.Length)
                            {
                                found[name] = m.Base + t;
                                near = i;
                            }
                            break;
                        }
                }
                if (near < 0)
                    return null;
            }
            return found;
        }

        Godot(Proc p, Dictionary<string, long> functions)
        {
            this.p = p;
            fn = functions;
            foreach (var need in new[] { "variant_call", "variant_destroy", "string_new_with_utf8_chars_and_len", "string_to_utf8_chars", "get_variant_from_type_constructor", "get_variant_to_type_constructor", "variant_get_ptr_destructor", "object_get_instance_from_id" })
                if (!fn.ContainsKey(need))
                    throw new NotSupportedException("this Godot version has no " + need);
            mem = p.Alloc(0x1000 + Room + Out);
            node = mem + 0x40;
            var made = p.Calls(new[] { (fn["get_variant_from_type_constructor"], new[] { (long)TString }), (fn["get_variant_from_type_constructor"], new[] { (long)TObject }), (fn["get_variant_to_type_constructor"], new[] { (long)TString }), (fn["variant_get_ptr_destructor"], new[] { (long)TString }) });
            fromString = made[0];
            toString = made[2];
            freeString = made[3];
            long obj = p.Call(fn.TryGetValue("classdb_construct_object2", out var c2) ? c2 : fn["classdb_construct_object"], Name("GDScript")), script = mem + 0x60;
            p.Write(mem + 0x20, obj);
            p.Call(made[1], script, mem + 0x20);
            Invoke(script, Name("set_source_code"), Bridge, mem + 0x80);
            Invoke(script, Name("reload"), null, mem + 0x80);
            if (p.I64(mem + 0x88) != 0)
                throw new NotSupportedException("the game couldn't compile PCEngine's script.");
            Invoke(script, Name("new"), null, node);
            if (p.I32(node) != TObject)
                throw new NotSupportedException("the game couldn't make PCEngine's node.");
            ask = Name("ask");
        }
        /// <summary>A StringName, made once and kept.</summary>
        long Name(string s)
        {
            long at = mem + 0x200 + names++ * 0x40;
            var b = Encoding.UTF8.GetBytes(s + "\0");
            p.Write(at + 8, b);
            if (!fn.ContainsKey("string_name_new_with_utf8_chars"))
            {
                if (makeName == 0)
                    makeName = p.Call(fn["variant_get_ptr_constructor"], 21, 2);
                p.Write(mem + 0xE0, mem + 0xE8);
                p.Calls(new[] { (fn["string_new_with_utf8_chars_and_len"], new[] { mem + 0xE8, at + 8, b.Length - 1 }), (makeName, new[] { at, mem + 0xE0 }), (freeString, new[] { mem + 0xE8 }) });
                return at;
            } // 4.1 makes names from texts only
            p.Call(fn["string_name_new_with_utf8_chars"], at, at + 8);
            return at;
        }
        /// <summary>variant.method(text): the answer goes into the variant at result.</summary>
        void Invoke(long self, long method, string arg, long result)
        {
            long str = mem + 0xA0, v = mem + 0xA8, list = mem + 0xC0, error = mem + 0xC8, text = mem + 0x1000;
            var calls = new List<(long, long[])>();
            p.Write(list, v);
            p.Write(error, new byte[16]);
            p.Write(result, new byte[24]);
            if (arg != null)
            {
                var b = Encoding.UTF8.GetBytes(arg);
                if (b.Length >= Room)
                    throw new NotSupportedException("That is too long.");
                p.Write(text, b);
                calls.Add((fn["string_new_with_utf8_chars_and_len"], new[] { str, text, b.Length }));
                calls.Add((fromString, new[] { v, str }));
                calls.Add((freeString, new[] { str }));
            }
            calls.Add((fn["variant_call"], new[] { self, method, list, arg != null ? 1L : 0L, result, error }));
            if (arg != null)
                calls.Add((fn["variant_destroy"], new[] { v }));
            p.Calls(calls);
            if (p.I32(error) != 0)
                throw new NotSupportedException($"the game refused a call ({p.I32(error)}).");
        }
        protected virtual string Ask(string code)
        {
            long answer = mem + 0x80, str = mem + 0xD8, text = mem + 0x1000 + Room;
            Invoke(node, ask, code, answer);
            int n = (int)p.Calls(new[] { (toString, new[] { str, answer }), (fn["string_to_utf8_chars"], new[] { str, text, (long)Out }), (freeString, new[] { str }), (fn["variant_destroy"], new[] { answer }) })[1];
            return Encoding.UTF8.GetString(p.Read(text, Math.Clamp(n, 0, Out)));
        }
        /// <summary>
        /// Runs GDScript lines as a function's body in the game and returns what it returns, as text. `bridge.mem` keeps values between calls, `bridge.every["name"] = func(delta): ...` runs each frame until erased, `tree` is the scene tree.
        /// </summary>
        public string Eval(string code)
        {
            lock (gate)
            {
                var r = Ask(code.Replace("\r", ""));
                return r.StartsWith("ok ") ? r[3..] : r == "busy" ? throw new TimeoutException("The game didn't answer: it is paused, loading or stopped.") : throw new FormatException("The game couldn't understand that.");
            }
        }
        public JsonElement Json(string code) => JsonDocument.Parse(Eval(code)).RootElement;
        public virtual long[] Pointers(IEnumerable<string> ids) => p.Calls(ids.Select(i => (fn["object_get_instance_from_id"], new[] { long.Parse(i, CultureInfo.InvariantCulture) })).ToArray());
        public virtual void Leave()
        {
            try
            {
                Eval("bridge.leave()");
            }
            catch (Exception e) when (e is TimeoutException or FormatException or BadAddress or System.ComponentModel.Win32Exception) { }
        }
    }
}
