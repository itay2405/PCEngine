using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>Functions that never come back: they end the program, throw, or only call others that do. What stands behind a call to one belongs to something else.</summary>
    public sealed partial class Analysis
    {
        readonly ConcurrentDictionary<int, bool> never = new();
        static readonly HashSet<string> final = new(StringComparer.Ordinal) { "ExitProcess", "ExitThread", "FreeLibraryAndExitThread", "RtlExitUserProcess", "RtlExitUserThread", "RtlRaiseStatus", "FatalExit", "FatalAppExitA", "FatalAppExitW", "abort", "exit", "Exit", "quick_exit", "CxxThrowException", "CxxRethrow", "terminate", "std_terminate", "invoke_watson", "invalid_parameter_noinfo_noreturn", "longjmp", "report_gsfailure", "report_rangecheckfailure", "report_securityfailure", "scrt_fastfail", "amsg_exit", "purecall", "RaiseFailFastException", "std_terminate_noexcept" };
        static bool Final(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            name = name[(name.LastIndexOf('!') + 1)..];
            if (name.StartsWith('?'))
                return name.StartsWith("?terminate@@") || name.StartsWith("?_X") && name.Contains("@std@@") || name.StartsWith("?_Throw_C"); // std::_Xlength_error and its like
            name = name.TrimStart('_', '@');
            int c = name.IndexOf('@');
            return final.Contains(c > 0 ? name[..c] : name);
        }

        /// <summary>Whether this instruction calls something that never comes back.</summary>
        public bool Never(in Instruction i) => Never(i, 0);
        public bool NeverBack(long f) => Never(f - Base, 0);
        bool Never(in Instruction i, int deep) => i.FlowControl switch { FlowControl.Call => i.IsCallNear && Never((long)i.NearBranchTarget - Base, deep), FlowControl.IndirectCall => Imported(i) is { } n && Final(n), _ => false };
        string Imported(in Instruction i)
        {
            if (i.Op0Kind != OpKind.Memory || i.MemoryIndex != Register.None || !i.IsIPRelativeMemoryOperand && i.MemoryBase != Register.None)
                return null;
            long at = (i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : Is64 ? (long)i.MemoryDisplacement64 : (uint)i.MemoryDisplacement64) - Base;
            return at > 0 && at < img.Length ? Imports.GetValueOrDefault((int)at) : null;
        }

        bool Never(long to, int deep)
        {
            if (to <= 0 || to >= img.Length || !IsCode((int)to))
                return false;
            int f = (int)to;
            if (never.TryGetValue(f, out var known))
                return known;
            if (Final(Exports.GetValueOrDefault(f)) || Final(Debug.GetValueOrDefault(f)) || Final(Library.GetValueOrDefault(f)))
                return never[f] = true;
            if (Exports.GetValueOrDefault(f) is "RtlRaiseException" or "RaiseException")
                return never[f] = false; /* whoever catches it may let it go on */
            if (deep > 12)
                return false; /* not remembered: from nearer it may be seen */
            never[f] = false; /* one that calls itself comes back, until shown otherwise */
            return never[f] = Walk(f, deep);
        }

        /// <summary>Follows every way through a function until one comes back.</summary>
        bool Walk(int f, int deep)
        {
            var (start, end) = Function(Base + f);
            if (start != Base + f)
                return false;
            var seen = new HashSet<int>();
            var todo = new Stack<int>();
            todo.Push(f);
            bool ended = false;
            var reader = new ByteArrayCodeReader(img);
            var d = Decoder.Create(Is64 ? 64 : 32, reader);
            int e = (int)(end - Base);
            while (todo.Count > 0)
            {
                int q = todo.Pop();
                while (true)
                {
                    if (q < f || q >= e || Laid(q) >= 0)
                        return false;
                    if (!seen.Add(q))
                        break;
                    if (seen.Count > 1500)
                        return false;
                    reader.Position = q;
                    d.IP = (ulong)(Base + q);
                    d.Decode(out var i);
                    if (i.IsInvalid)
                        return false;
                    q += i.Length;
                    bool stop = false;
                    switch (i.FlowControl)
                    {
                        case FlowControl.Return:
                            return false;
                        case FlowControl.Call or FlowControl.IndirectCall when Never(i, deep + 1):
                            ended = stop = true;
                            break;
                        case FlowControl.ConditionalBranch:
                            {
                                long t = (long)i.NearBranchTarget - Base;
                                if (t >= f && t < e)
                                    todo.Push((int)t);
                                else if (!Never(t, deep + 1))
                                    return false;
                                break;
                            }
                        case FlowControl.UnconditionalBranch:
                            {
                                long t = i.IsJmpShortOrNear ? (long)i.NearBranchTarget - Base : -1;
                                if (t >= f && t < e)
                                {
                                    q = (int)t;
                                    break;
                                }
                                if (!Never(t, deep + 1))
                                    return false;
                                ended = stop = true;
                                break;
                            }
                        case FlowControl.IndirectBranch:
                            if (!Final(Imported(i)))
                                return false;
                            ended = stop = true;
                            break;
                        case FlowControl.Exception:
                            ended = stop = true;
                            break; // ud2
                        case FlowControl.Interrupt:
                            if (i.Mnemonic == Mnemonic.Int && i.Immediate8 == 0x29)
                                ended = stop = true; /* fast fail */
                            else if (i.Mnemonic != Mnemonic.Int3)
                                return false;
                            else if (q >= e)
                                stop = true; /* a stop for debuggers: it goes on */
                            break;
                    }
                    if (stop)
                        break;
                }
            }
            return ended;
        }
    }
}
