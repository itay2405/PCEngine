using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PCEngine
{
    /// <summary>
    /// Calls a function from inside a .NET game. PCEngine writes the question into the game's memory and gets the answer in the same place:
    /// "+" and what came back, "!" and the game's own error, "?" and what is wrong with the question.
    /// </summary>
    public static class NetCall
    {
        const int Room = 4000; static readonly CultureInfo C = CultureInfo.InvariantCulture; static object kept; // the last answer, so it isn't cleaned up before somebody looked at it
        /// <summary>For .NET Framework, which passes one text. / For .NET, which passes a place and a size.</summary>
        public static int Old(string at) => Answer((IntPtr)long.Parse(at, C)); public static int New(IntPtr at, int size) => Answer(at);
        /// <summary>The same, for a thread of the game that is led here. .NET hands out such a door by itself, .NET Framework has to be asked for one.</summary>
        delegate int Way(IntPtr at, int size); static readonly Way door = New;
        static int Answer(IntPtr at)
        {
            string says;
            try
            {
                says = Do(Marshal.PtrToStringUni(at).Split('\u0001'));
            }
            catch (TargetInvocationException e) { var x = e.InnerException ?? e; says = "!" + x.GetType().Name + ". " + x.Message; }
            catch (Exception e) { says = "?" + e.Message; }
            if (says.Length > Room)
                says = says.Substring(0, Room) + "\u2026";
            var c = (says + "\0").ToCharArray();
            Marshal.Copy(c, 0, at, c.Length);
            return 0;
        }

        // what to do, the function's record, its number in its file, the file, the object, the object's class, then the values
        static string Do(string[] q)
        {
            if (q[0] == "door")
                return "+" + Marshal.GetFunctionPointerForDelegate(door).ToInt64().ToString(C);
            if (q[0] == "follow") // a weak handle: a place that doesn't move, where the runtime itself writes down where the object is now
                return "+" + GCHandle.ToIntPtr(GCHandle.Alloc(At(q[1], q[2]), GCHandleType.Weak)).ToInt64().ToString(C);
            var id = (IntPtr)long.Parse(q[1], C);
            int token = int.Parse(q[2], C);
            MethodBase m = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (!a.IsDynamic && a.GetName().Name == q[3])
                    try
                    {
                        var x = a.ManifestModule.ResolveMethod(token);
                        if (x.MethodHandle.Value == id)
                        {
                            m = x;
                            break;
                        }
                    }
                    catch (Exception e) when (e is ArgumentException or NotSupportedException or BadImageFormatException) { }
            if (m == null)
                return "?The game no longer has this function.";
            if (q[0] == "make")
            {
                RuntimeHelpers.PrepareMethod(m.MethodHandle);
                return "+";
            }
            var ps = m.GetParameters();
            var v = new object[ps.Length];
            for (int i = 0; i < v.Length; i++)
                try
                {
                    v[i] = Value(q[6 + i], ps[i].ParameterType);
                }
                catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or InvalidCastException) { return $"?\"{q[6 + i]}\" doesn't fit {ps[i].Name}, which is a {ps[i].ParameterType.Name}."; }
            var on = m.IsStatic ? null : At(q[4], q[5]);
            if (!m.IsStatic && !m.DeclaringType.IsInstanceOfType(on))
                return $"?That object isn't a {m.DeclaringType.Name}.";
            kept = m is ConstructorInfo n && on == null ? n.Invoke(v) : m.Invoke(on, v);
            return "+" + (m is MethodInfo { ReturnType: var r } && r == typeof(void) ? "Done." : Show(kept));
        }
        static object Value(string t, Type k)
        {
            if (k.IsByRef)
                k = k.GetElementType();
            t = t.Trim();
            if (k == typeof(string))
                return t == "null" ? null : t.Length > 1 && t[0] == '"' && t[t.Length - 1] == '"' ? t.Substring(1, t.Length - 2) : t;
            if (Nullable.GetUnderlyingType(k) is { } u)
                return t is "null" or "" ? null : Value(t, u);
            if (k == typeof(bool))
                return t.ToLowerInvariant() is "true" or "yes" or "1" or "on" ? true : t.ToLowerInvariant() is "false" or "no" or "0" or "off" ? false : throw new FormatException();
            if (k.IsEnum)
                return Enum.Parse(k, t, true);
            if (k == typeof(IntPtr))
                return (IntPtr)Convert.ToInt64(t, 16);
            if (k.IsPrimitive)
                return t.StartsWith("0x") && k != typeof(float) && k != typeof(double) ? Convert.ChangeType(Convert.ToInt64(t, 16), k, C) : Convert.ChangeType(t, k, C);
            if (k == typeof(decimal))
                return decimal.Parse(t, C);
            if (k.IsValueType)
            {
                var f = Parts(k);
                var w = t.Split(',');
                if (w.Length != f.Length)
                    throw new FormatException();
                var o = Activator.CreateInstance(k);
                for (int i = 0; i < f.Length; i++)
                    f[i].SetValue(o, Value(w[i], f[i].FieldType));
                return o;
            }
            if (t is "null" or "0" or "")
                return null;
            int cut = t.IndexOf(':');
            if (cut < 0)
                throw new FormatException();
            var got = At(t.Substring(0, cut), t.Substring(cut + 1));
            return k.IsInstanceOfType(got) ? got : throw new FormatException();
        }
        static FieldInfo[] Parts(Type k) => k.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static string Show(object o)
        {
            switch (o)
            {
                case null:
                    return "null";
                case string s:
                    return "\"" + s + "\"";
                case bool b:
                    return b ? "true" : "false";
                case Enum e:
                    return e.ToString();
                case float f:
                    return f.ToString("R", C);
                case double d:
                    return d.ToString("R", C);
                case IntPtr p:
                    return p.ToInt64().ToString("X");
                case IConvertible n:
                    return n.ToString(C);
                case ValueType v when Parts(v.GetType()) is { Length: > 0 and < 17 } l:
                    return string.Join(", ", l.Select(f => Show(f.GetValue(v))));
                default:
                    return "@" + where(o).ToInt64().ToString("X") + "@" + GCHandle.ToIntPtr(GCHandle.Alloc(o, GCHandleType.Weak)).ToInt64().ToString("X");
            }
        }

        /// <summary>The object at an address, if one of the class PCEngine saw there still is: .NET moves objects around.</summary>
        static object At(string at, string cls)
        {
            var a = (IntPtr)long.Parse(at, C);
            if (a == IntPtr.Zero || Marshal.ReadIntPtr(a) != (IntPtr)long.Parse(cls, C))
                throw new InvalidOperationException("The game just moved or cleaned up that object. Find it again.");
            return what(a);
        }
        static readonly Func<IntPtr, object> what = Same<IntPtr, object>(); static readonly Func<object, IntPtr> where = Same<object, IntPtr>();
        static Func<A, B> Same<A, B>()
        {
            var d = new DynamicMethod("same", typeof(B), new[] { typeof(A) }, typeof(NetCall).Module, true);
            var g = d.GetILGenerator();
            g.Emit(OpCodes.Ldarg_0);
            g.Emit(OpCodes.Ret);
            return (Func<A, B>)d.CreateDelegate(typeof(Func<A, B>));
        }
    }
}
