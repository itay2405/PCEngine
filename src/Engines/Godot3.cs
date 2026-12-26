using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// Godot 3 games. The engine keeps its C interface (GDNative 1.0, a frozen list of functions) as one table of pointers in the exe, found by its shape and used the way Godot 4's is.
    /// Differences for who writes scripts: Godot 3's GDScript, and code to run each frame is a text too: bridge.each("name", "lines using delta").
    /// </summary>
    public sealed class Godot3 : Godot
    {
        const string Bridge = @"extends Node
var every := {}
var mem := {}
var _made := {}
var _queue := []
var _lock := Mutex.new()
func _init():
	pause_mode = Node.PAUSE_MODE_PROCESS
	process_priority = 1000
	Engine.get_main_loop().root.call_deferred('add_child', self)
func ask(code):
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
func list(x):
	return mem['list']
func _process(delta):
	while true:
		_lock.lock()
		var item = _queue.pop_front()
		if item != null: item.state = 1
		_lock.unlock()
		if item == null: break
		item.answer = _run(item.code)
		item.state = 2
	for k in every.keys():
		if every.has(k): every[k].run(delta)
func _make(code, head):
	var s = GDScript.new()
	s.source_code = 'extends Reference\nvar bridge\nvar tree\n' + head + '\n\t' + code.replace('\n', '\n\t') + '\n'
	if s.reload() != OK: return null
	var o = s.new()
	o.bridge = self
	o.tree = get_tree()
	return o
func _run(code):
	if not _made.has(code):
		var o = _make(code, 'func run():')
		if o == null: return 'wrong'
		if _made.size() > 100: _made.clear()
		_made[code] = o
	return 'ok ' + str(_made[code].run())
func each(name, code):
	var o = _make(code, 'func run(delta):')
	if o == null: return 'wrong'
	every[name] = o
func leave():
	every.clear()
	queue_free()
";
        // places in the 1.0 list (modules/gdnative/gdnative_api.json in Godot's repository)
        const int NewString = 514, NewObject = 527, AsString = 541, CallIt = 564, FreeVariant = 570, Wide = 576, WideText = 579, Length = 583, FreeString = 721, Constructor = 735, Count = 744, Room = 1 << 17; public const int Object = 17;

        /// <summary>The table: {0 core, 1, 0, -, next table, how many extensions, their list, functions}. 0 when there is none.</summary>
        static long Table(Proc p)
        {
            var m = p.Main;
            if (m == null)
                return 0;
            int pe = p.I32(m.Base + 0x3C), count = BitConverter.ToUInt16(p.Read(m.Base + pe + 6, 2), 0), sections = pe + 24 + BitConverter.ToUInt16(p.Read(m.Base + pe + 20, 2), 0);
            long code = 0, codeEnd = 0;
            var data = new List<(long at, int size)>();
            for (int i = 0; i < count; i++)
            {
                var h = p.Read(m.Base + sections + i * 40, 40);
                long at = m.Base + BitConverter.ToInt32(h, 12);
                int size = Math.Min(BitConverter.ToInt32(h, 8), BitConverter.ToInt32(h, 16));
                if ((BitConverter.ToUInt32(h, 36) & 0x20000000) != 0)
                {
                    if (code == 0)
                    {
                        code = at;
                        codeEnd = at + size;
                    }
                }
                else if (size > 0)
                    data.Add((at, size));
            }
            foreach (var (at, size) in data)
            {
                var b = new byte[size];
                for (int o = 0; o < size; o += 1 << 20)
                    if (p.TryRead(at + o, Math.Min(1 << 20, size - o), out var part))
                        part.CopyTo(b, o);
                long Q(int i) => BitConverter.ToInt64(b, i);
                bool Fn(int i)
                {
                    long v = Q(i);
                    return v >= code && v < codeEnd;
                }
                for (int i = 0; i + 40 + Count * 8 <= b.Length; i += 8)
                {
                    if (Q(i) != 0x1_0000_0000 || Q(i + 8) != 0 || Q(i + 24) < 0 || Q(i + 24) > 32)
                        continue;
                    bool good = true;
                    for (int k = 0; k < Count && good; k += 31)
                        good = Fn(i + 40 + k * 8);
                    if (good && Fn(i + 40 + (Count - 1) * 8))
                        return at + i + 40;
                }
            }
            return 0;
        }
        public static new Godot3 For(Proc p)
        {
            long t = Table(p);
            return t == 0 ? null : new Godot3(p, t);
        }

        readonly long table, mem, node, ask, list; int names; long F(int i) => p.I64(table + i * 8); long Do(int f, params long[] a) => p.Call(F(f), a);
        Godot3(Proc p, long table) : base(p)
        {
            this.table = table;
            mem = p.Alloc(0x1000 + Room);
            node = mem + 0x40;
            long script = mem + 0x60, answer = mem + 0x80;
            p.Write(mem + 0x1000, Encoding.UTF8.GetBytes("GDScript\0"));
            Do(NewObject, script, p.Call(Do(Constructor, mem + 0x1000)));
            Invoke(script, Name("set_source_code"), Bridge.Replace("\r", ""), answer);
            Invoke(script, Name("reload"), null, answer);
            if (p.I64(answer + 8) != 0)
                throw new NotSupportedException("the game couldn't compile PCEngine's script.");
            Invoke(script, Name("new"), null, node);
            if (p.I32(node) != Object)
                throw new NotSupportedException("the game couldn't make PCEngine's node.");
            ask = Name("ask");
            list = Name("list");
        }
        long Name(string s)
        {
            long at = mem + 0x200 + names++ * 0x10, text = mem + 0x1000;
            p.Write(text, Encoding.Unicode.GetBytes(s + "\0"));
            p.Write(at, 0L);
            Do(Wide, at, text, s.Length);
            return at;
        }
        /// <summary>variant.method(text): the answer goes into the variant at result.</summary>
        void Invoke(long self, long method, string arg, long result)
        {
            long str = mem + 0xA0, v = mem + 0xA8, args = mem + 0xC0, error = mem + 0xC8, text = mem + 0x1000;
            var calls = new List<(long, long[])>();
            p.Write(args, v);
            p.Write(error, new byte[16]);
            p.Write(result, new byte[24]);
            p.Write(str, 0L);
            if (arg != null)
            {
                var b = Encoding.Unicode.GetBytes(arg + "\0");
                if (b.Length > Room)
                    throw new NotSupportedException("That is too long.");
                p.Write(text, b);
                calls.Add((F(Wide), new[] { str, text, arg.Length }));
                calls.Add((F(NewString), new[] { v, str }));
                calls.Add((F(FreeString), new[] { str }));
            }
            calls.Add((F(CallIt), new[] { result, self, method, args, arg != null ? 1L : 0L, error }));
            if (arg != null)
                calls.Add((F(FreeVariant), new[] { v }));
            p.Calls(calls);
            if (p.I32(error) != 0)
                throw new NotSupportedException($"the game refused a call ({p.I32(error)}).");
        }
        protected override string Ask(string code)
        {
            long answer = mem + 0x80, str = mem + 0xD8;
            Invoke(node, ask, code.Replace("JSON.stringify(", "JSON.print("), answer);
            p.Write(str, Do(AsString, answer));
            long at = Do(WideText, str);
            int n = (int)Do(Length, str); // a String comes back in rax: one pointer
            var r = at == 0 ? "" : Encoding.Unicode.GetString(p.Read(at, Math.Clamp(n, 0, 1 << 22) * 2));
            p.Calls(new[] { (F(FreeString), new[] { str }), (F(FreeVariant), new[] { answer }) });
            return r;
        }
        /// <summary>The game puts the objects in a list, and their addresses are read out of that. Counted ones are kept directly, others behind a small record.</summary>
        public override long[] Pointers(IEnumerable<string> ids)
        {
            var all = ids.ToList();
            var o = new List<long>();
            long answer = mem + 0x80;
            foreach (var part in all.Chunk(2000))
            {
                Eval($"var o = []\nfor i in [{string.Join(", ", part)}]: o.append(instance_from_id(i) if i != 0 else null)\nbridge.mem.list = o");
                Invoke(node, list, "", answer);
                long made = p.I64(answer + 8), items = 0;
                for (int i = 8; i <= 0x18 && items == 0; i += 8)
                    if (p.TryRead(made + i, 8, out var b) && BitConverter.ToInt64(b) is var q && q > 0x10000 && p.TryRead(q, part.Length * 24, out var v) && Enumerable.Range(0, part.Length).All(k => BitConverter.ToInt32(v, k * 24) is 0 or Object))
                        items = q;
                for (int k = 0; k < part.Length; k++)
                    o.Add(items == 0 ? 0 : At(items + k * 24));
                Do(FreeVariant, answer);
                Eval("bridge.mem.erase('list')");
            }
            return o.ToArray();
        }
        long At(long variant)
        {
            if (p.I32(variant) != Object)
                return 0;
            long rc = p.I64(variant + 8), direct = p.I64(variant + 16);
            return rc != 0 ? p.I64(rc) : direct;
        }
    }
}
