using System;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    public enum O : byte
    {
        Num, Var, Frame, Load, Undef, Low, Zext, Sext, Ins, Add, Sub, Mul, And, Or, Xor, Shl, Shr, Sar, Rol, Ror, Neg, Not, Div, Mod, UDiv, UMod, MulHi, UMulHi, IDiv, IMod, UDiv2, UMod2,
        FAdd, FSub, FMul, FDiv, FMin, FMax, FSqrt, FNeg, FAbs, I2F, F2I, F2IR, F2F, Eq, Ne, Lt, Le, Gt, Ge, ULt, ULe, UGt, UGe, FEq, FNe, FLt, FLe, FGt, FGe, FNan, LAnd, LOr, LNot, Sel, Flags, Cond, Call, Asm, Pack, Cookie
    }
    public enum Cc : byte
    {
        O, NO, B, AE, E, NE, BE, A, S, NS, P, NP, L, GE, LE, G
    }

    /// <summary>A value of the pseudocode: an operation on other values. Sizes are in bytes. Never changed after it is made.</summary>
    public sealed class Ex
    {
        public O Op; public int Size; public Ex[] A = none; public UInt128 N; public Va V; public string Name; /// <summary>Loads: read as a decimal number. Float compares: also true when a side isn't a number.</summary>
        public bool F; public long At; static readonly Ex[] none = new Ex[0];
        public long I => Size >= 8 ? (long)(ulong)N : Size == 4 ? (int)(uint)N : Size == 2 ? (short)(ushort)N : (sbyte)(byte)N;
        public bool Is(O o) => Op == o; public bool IsNum => Op == O.Num;
        public IEnumerable<Ex> All()
        {
            yield return this;
            foreach (var a in A)
                foreach (var x in a.All())
                    yield return x;
        }
        public bool Any(Func<Ex, bool> f)
        {
            if (f(this))
                return true;
            foreach (var a in A)
                if (a.Any(f))
                    return true;
            return false;
        }
        public bool Impure => Any(x => x.Op == O.Call || x.Op == O.Asm && x.F); public bool Loads => Any(x => x.Op == O.Load);
        public bool Same(Ex b)
        {
            if (ReferenceEquals(this, b))
                return true;
            if (Op != b.Op || Size != b.Size || N != b.N || V != b.V || F != b.F || Name != b.Name || A.Length != b.A.Length || Op is O.Call or O.Asm or O.Undef)
                return false;
            for (int i = 0; i < A.Length; i++)
                if (!A[i].Same(b.A[i]))
                    return false;
            return true;
        }
        /// <summary>The same words, calls included.</summary>
        public bool Reads(Ex b)
        {
            if (Op != b.Op || Size != b.Size || N != b.N || V?.Root != b.V?.Root || F != b.F || Name != b.Name || A.Length != b.A.Length)
                return false;
            for (int i = 0; i < A.Length; i++)
                if (!A[i].Reads(b.A[i]))
                    return false;
            return true;
        }
        public static UInt128 Mask(int size) => size >= 16 ? UInt128.MaxValue : (UInt128.One << size * 8) - 1;
        public static Ex Num(UInt128 n, int size) => new() { Op = O.Num, N = n & Mask(size), Size = size }; public static Ex Num(long n, int size) => Num((UInt128)(Int128)n, size); public static Ex Num(int n, int size) => Num((long)n, size);
        public static Ex Of(Va v) => new() { Op = O.Var, V = v, Size = v.Size }; public static Ex Frame(long at, int size) => new() { Op = O.Frame, N = (UInt128)(Int128)at, Size = size }; public long Slot => (long)(ulong)N;
        public static Ex Load(Ex at, int size, bool real = false) => new() { Op = O.Load, A = new[] { at }, Size = size, F = real }; public static Ex Undef(int size) => new() { Op = O.Undef, Size = size };
        public static Ex Raw(O op, int size, string name, bool f, params Ex[] a) => new() { Op = op, Size = size, Name = name, F = f, A = a };
        public static Ex Low(Ex e, int n) => e.Size <= n ? e : Mk(O.Low, n, e); public static Ex Fit(Ex e, int n, bool signed = false) => e.Size == n ? e : e.Size > n ? Low(e, n) : Mk(signed ? O.Sext : O.Zext, n, e);
        /// <summary>The same operation with other operands.</summary>
        public Ex With(Ex[] a)
        {
            for (int i = 0; ; i++)
            {
                if (i == a.Length)
                    return this;
                if (!ReferenceEquals(a[i], A[i]))
                    break;
            }
            if (Op is O.Load or O.Call or O.Asm or O.Pack or O.Flags)
                return new Ex { Op = Op, Size = Size, A = a, Name = Name, F = F, N = N, At = At };
            return Mk(Op, Size, F, N, a);
        }
        public static Ex Mk(O op, int size, params Ex[] a) => Mk(op, size, false, 0, a);

        /// <summary>Makes an operation and puts it in its simplest form.</summary>
        public static Ex Mk(O op, int size, bool f, UInt128 n, Ex[] a)
        {
            Ex x = a.Length > 0 ? a[0] : null, y = a.Length > 1 ? a[1] : null;
            Ex Self() => new()
            {
                Op = op,
                Size = size,
                A = a,
                F = f,
                N = n
            };
            if (x != null && x.IsNum && (y == null || y.IsNum) && a.Length <= 2 && op is >= O.Low and <= O.Not and not O.Ins || x != null && y != null && x.IsNum && y.IsNum && op is >= O.Eq and <= O.UGe)
                return Num(Sums.Do(op, size, false, x.N, y?.N ?? 0, x.Size, null), size);
            switch (op)
            {
                case O.Low:
                    if (x.Size == size)
                        return x;
                    switch (x.Op)
                    {
                        case O.Low:
                            return Low(x.A[0], size);
                        case O.Zext:
                        case O.Sext:
                            {
                                var i = x.A[0];
                                return i.Size == size ? i : i.Size > size ? Low(i, size) : Mk(x.Op, size, i);
                            }
                        case O.Ins:
                            if (size <= x.A[1].Size)
                                return Low(x.A[1], size);
                            break;
                        case O.Load:
                            return Load(x.A[0], size, x.F && size == x.Size || size is 4 or 8 && x.Size == 16 && x.F);
                        case O.Undef:
                            return Undef(size);
                        case O.Add:
                        case O.Sub:
                        case O.Mul:
                            if (x.Size > 8)
                                break;
                            return Mk(x.Op, size, Low(x.A[0], size), Low(x.A[1], size));
                        case O.And:
                        case O.Or:
                        case O.Xor:
                            if (x.Size == 16 && size is 4 or 8 && x.A[1].IsNum && !x.Is(O.Or))
                            {
                                var sign = UInt128.One << size * 8 - 1;
                                if (x.Is(O.Xor) && (x.A[1].N & Mask(size)) == sign)
                                    return Mk(O.FNeg, size, Low(x.A[0], size));
                                if (x.Is(O.And) && (x.A[1].N & Mask(size)) == sign - 1)
                                    return Mk(O.FAbs, size, Low(x.A[0], size));
                            }
                            return Mk(x.Op, size, Low(x.A[0], size), Low(x.A[1], size));
                        case O.Neg:
                        case O.Not:
                            return Mk(x.Op, size, Low(x.A[0], size));
                        case O.Shl:
                            if (x.A[1].IsNum && x.A[1].N < (UInt128)(size * 8))
                                return Mk(O.Shl, size, Low(x.A[0], size), x.A[1]);
                            break;
                        case O.Sel:
                            return Mk(O.Sel, size, x.A[0], Low(x.A[1], size), Low(x.A[2], size));
                        case O.Shr:
                            if (size == 1 && x.A[1].IsNum && x.A[1].N == 8 && x.A[0] is { Op: O.Or } or && or.A[1] is { Op: O.Shl } hi && hi.A[1].IsNum && hi.A[1].N == 8 && hi.A[0].Is(O.Zext) && hi.A[0].A[0].Size == 1 && or.A[0].Is(O.And))
                                return hi.A[0].A[0];
                            if (x.A[1].IsNum && x.A[1].N % 8 == 0 && x.A[0].Is(O.Load) && (int)x.A[1].N / 8 + size <= x.A[0].Size)
                            {
                                var l = x.A[0];
                                return Load(Mk(O.Add, l.A[0].Size, l.A[0], Num((long)x.A[1].N / 8, l.A[0].Size)), size, l.F);
                            }
                            if (x.A[1].IsNum && x.A[0].Is(O.Pack) && (int)x.A[1].N % (Lane(x.A[0]) * 8) == 0 && Lane(x.A[0]) == size && Packed(x.A[0], (int)x.A[1].N / (size * 8)) is { } far)
                                return far;
                            break;
                        case O.Asm when x.Name is "strlen" or "wcslen" && size >= 4:
                            return Raw(O.Asm, size, x.Name, x.F, x.A);
                        case O.Pack:
                            if (Packed(x, 0) is { } p && p.Size >= size)
                                return Low(p, size);
                            break;
                    }
                    break;
                case O.Zext:
                    if (x.Size == size)
                        return x;
                    if (x.Is(O.Zext))
                        return Mk(O.Zext, size, x.A[0]);
                    if (x.Is(O.Undef))
                        return Undef(size);
                    break;
                case O.Sext:
                    if (x.Size == size)
                        return x;
                    if (x.Op is O.Sext or O.Zext)
                        return Mk(x.Op, size, x.A[0]);
                    if (x.Is(O.Undef))
                        return Undef(size);
                    break;
                case O.Ins:
                    if (y.Size >= size)
                        return y;
                    if (x.Is(O.Undef))
                        return Mk(O.Zext, size, y);
                    if (x.IsNum && y.IsNum)
                        return Num(x.N & ~Mask(y.Size) | y.N, size);
                    if (x.IsNum && x.N >> y.Size * 8 == 0)
                        return Mk(O.Zext, size, y);
                    if (x.Is(O.Ins) && x.A[1].Size <= y.Size)
                        return Mk(O.Ins, size, x.A[0], y);
                    break;
                case O.Add:
                    if (x.IsNum)
                        (x, y, a) = (y, x, new[] { y, x });
                    if (y.IsNum)
                    {
                        if (y.N == 0)
                            return x;
                        if (x.Is(O.Frame))
                            return Frame(x.Slot + y.I, size);
                        if (x.Is(O.Add) && x.A[1].IsNum)
                            return Mk(O.Add, size, x.A[0], Num(x.A[1].N + y.N, size));
                        break;
                    }
                    if (y.Is(O.Frame) && !x.Is(O.Frame))
                        (x, y, a) = (y, x, new[] { y, x });
                    if (x.Is(O.Add) && x.A[1].IsNum)
                        return Mk(O.Add, size, Mk(O.Add, size, x.A[0], y), x.A[1]);
                    if (y.Is(O.Add) && y.A[1].IsNum)
                        return Mk(O.Add, size, Mk(O.Add, size, x, y.A[0]), y.A[1]);
                    {
                        var (bx, kx) = Times(x);
                        var (by, ky) = Times(y);
                        if (bx.Same(by) && !bx.Impure)
                            return Mk(O.Mul, size, bx, Num(kx + ky, size));
                    }
                    if (x.Is(O.Add) && !x.Impure && !y.Impure)
                        for (int j = 0; j < 2; j++)
                            if (Times(x.A[j]) is var (bj, kj) && Times(y) is var (bo, ko) && bj.Same(bo) && !bj.IsNum)
                                return Mk(O.Add, size, x.A[1 - j], Mk(O.Mul, size, bj, Num(kj + ko, size))); // z + y * 2 + y
                    if (y.Is(O.Add) && !x.Is(O.Add) && !x.Impure && !y.Impure && !x.IsNum)
                        for (int j = 0; j < 2; j++)
                            if (Times(y.A[j]) is var (bj, kj) && Times(x) is var (bo, ko) && bj.Same(bo) && !bj.IsNum)
                                return Mk(O.Add, size, y.A[1 - j], Mk(O.Mul, size, bj, Num(kj + ko, size))); // y + (z + y * 2)
                    if (y.Is(O.Neg))
                        return Mk(O.Sub, size, x, y.A[0]);
                    break;
                case O.Sub:
                    if (y.IsNum)
                        return Mk(O.Add, size, x, Num((UInt128)0 - y.N, size));
                    if (x.IsNum && x.N == 0)
                        return Mk(O.Neg, size, y);
                    if (x.Same(y) && !x.Impure)
                        return Num(0, size);
                    {
                        var (bx, kx) = Times(x);
                        var (by, ky) = Times(y);
                        if (bx.Same(by) && !bx.Impure)
                            return Mk(O.Mul, size, bx, Num(kx - ky, size));
                    }
                    if (x.Is(O.Add) && x.A[1].IsNum && !y.Is(O.Add))
                        return Mk(O.Add, size, Mk(O.Sub, size, x.A[0], y), x.A[1]);
                    if (y.Is(O.Mul) && y.A[1].IsNum && y.A[0].Op is O.Div or O.UDiv && y.A[0].A[1].IsNum && y.A[0].A[1].N == y.A[1].N && y.A[0].A[0].Same(x) && !x.Impure)
                        return Mk(y.A[0].Is(O.Div) ? O.Mod : O.UMod, size, x, y.A[1]);
                    break;
                case O.Mul:
                    if (x.IsNum)
                        (x, y, a) = (y, x, new[] { y, x });
                    if (y.IsNum)
                    {
                        if (y.N == 0 && !x.Impure)
                            return y;
                        if (y.N == 1)
                            return x;
                        if (x.Is(O.Mul) && x.A[1].IsNum)
                            return Mk(O.Mul, size, x.A[0], Num(x.A[1].N * y.N, size));
                        if (y.N == Mask(size))
                            return Mk(O.Neg, size, x);
                    }
                    break;
                case O.Shl:
                    if (y.IsNum)
                    {
                        if (y.N == 0)
                            return x;
                        if (y.N < 8 && size <= 8)
                            return Mk(O.Mul, size, x, Num(1L << (int)y.N, size));
                    }
                    break;
                case O.Shr:
                    if (y.IsNum && y.N == 0)
                        return x;
                    if (y.IsNum && x.Is(O.Shr) && x.A[1].IsNum)
                        return Mk(O.Shr, size, x.A[0], Num(y.N + x.A[1].N, 1));
                    if (y.IsNum && x.Is(O.Zext) && y.N >= (UInt128)(x.A[0].Size * 8))
                        return Num(0, size);
                    break;
                case O.Sar:
                    if (y.IsNum && y.N == 0)
                        return x;
                    break;
                case O.And:
                    if (x.IsNum)
                        (x, y, a) = (y, x, new[] { y, x });
                    if (x.Same(y) && !x.Impure)
                        return x;
                    if (y.IsNum)
                    {
                        if (y.N == Mask(size))
                            return x;
                        if (y.N == 0 && !x.Impure)
                            return y;
                        if ((y.N == 0xFF || y.N == 0xFFFF || y.N == 0xFFFFFFFF) && size <= 8)
                            return Mk(O.Zext, size, Low(x, y.N == 0xFF ? 1 : y.N == 0xFFFF ? 2 : 4));
                        if (x.Is(O.And) && x.A[1].IsNum)
                            return Mk(O.And, size, x.A[0], Num(x.A[1].N & y.N, size));
                        if (x.Is(O.Zext) && x.A[0].Size < size)
                            return Mk(O.Zext, size, Mk(O.And, x.A[0].Size, x.A[0], Low(y, x.A[0].Size)));
                    }
                    break;
                case O.Or:
                    if (size == 8 && x is { Op: O.Shl } up && up.A[1].IsNum && up.A[1].N == 32 && up.A[0] is { Op: O.Zext } hz && hz.A[0] is { Op: O.Load, Size: 4 } hl && y is { Op: O.Zext } lz && lz.A[0] is { Op: O.Load, Size: 4 } ll && hl.A[0].Same(Mk(O.Add, ll.A[0].Size, ll.A[0], Num(4, ll.A[0].Size))))
                        return Load(ll.A[0], 8);
                    if (x.IsNum)
                        (x, y, a) = (y, x, new[] { y, x });
                    if (x.Same(y) && !x.Impure)
                        return x;
                    if (y.IsNum)
                    {
                        if (y.N == 0)
                            return x;
                        if (y.N == Mask(size) && !x.Impure)
                            return y;
                    }
                    break;
                case O.Xor:
                    if (x.IsNum)
                        (x, y, a) = (y, x, new[] { y, x });
                    if (x.Same(y) && !x.Impure)
                        return Num(0, size);
                    if (y.IsNum)
                    {
                        if (y.N == 0)
                            return x;
                        if (y.N == Mask(size))
                            return Mk(O.Not, size, x);
                        if (x.Is(O.Xor) && x.A[1].IsNum)
                            return Mk(O.Xor, size, x.A[0], Num(x.A[1].N ^ y.N, size));
                        if (y.N == 1 && x.Is(O.Zext) && Truth(x.A[0]))
                            return Mk(O.Zext, size, Mk(O.LNot, 1, x.A[0]));
                        if (y.N == 1 && Truth(x))
                            return Mk(O.LNot, 1, x);
                    }
                    if (x.Is(O.Xor) && x.A[1].Same(y))
                        return x.A[0];
                    if (x.Is(O.Frame) || y.Is(O.Frame))
                        return Raw(O.Cookie, size, null, false, x, y);
                    break;
                case O.Neg:
                    if (x.Is(O.Neg))
                        return x.A[0];
                    break;
                case O.Not:
                    if (x.Is(O.Not))
                        return x.A[0];
                    break;
                case O.IDiv:
                case O.IMod: // the high half is only the low half's sign: an ordinary division
                    if (x.Is(O.Sar) && x.A[1].IsNum && x.A[1].N == (UInt128)(size * 8 - 1) && x.A[0].Same(y) || x.IsNum && y.IsNum && (x.N == 0 && y.I >= 0 || x.N == Mask(size) && y.I < 0))
                        return Mk(op == O.IDiv ? O.Div : O.Mod, size, y, a[2]);
                    break;
                case O.UDiv2:
                case O.UMod2:
                    if (x.IsNum && x.N == 0)
                        return Mk(op == O.UDiv2 ? O.UDiv : O.UMod, size, y, a[2]);
                    break;
                case O.Div:
                case O.UDiv:
                    if (y.IsNum && y.N == 1)
                        return x;
                    break;
                case O.FNeg:
                    if (x.Is(O.FNeg))
                        return x.A[0];
                    break;
                case O.LNot:
                    if (Flip(x) is { } nx)
                        return nx;
                    break;
                case O.LOr:
                    if (x.IsNum)
                        return x.N != 0 ? x : y;
                    if (y.IsNum && y.N == 0)
                        return x;
                    if (x.Is(O.FNan) && y.Is(O.FNe) && x.A[0].Same(y.A[0]) && x.A[1].Same(y.A[1]))
                        return Mk(O.FNe, 1, true, 0, y.A);
                    break;
                case O.LAnd:
                    if (x.IsNum)
                        return x.N == 0 ? x : y;
                    if (y.IsNum && y.N != 0)
                        return x;
                    if (x.Is(O.LNot) && x.A[0].Is(O.FNan) && y.Is(O.FEq))
                        return Mk(O.FEq, 1, false, 0, y.A);
                    break;
                case O.Eq:
                case O.Ne:
                    if (x.Is(O.Add) && !y.Impure && x.A[1].Same(y))
                        return Mk(op, 1, x.A[0], Num(0, x.Size));
                    if (x.IsNum && !y.IsNum)
                        (x, y, a) = (y, x, new[] { y, x });
                    if (y.IsNum)
                    {
                        if (x.Is(O.Zext) && y.N <= Mask(x.A[0].Size))
                            return Mk(op, 1, x.A[0], Low(y, x.A[0].Size));
                        if (y.N == 0 && Truth(x))
                            return op == O.Ne ? x : Mk(O.LNot, 1, x);
                        if (x.Is(O.Add) && x.A[1].IsNum)
                            return Mk(op, 1, x.A[0], Num(y.N - x.A[1].N, x.Size));
                        if (y.N == 0 && x.Is(O.Sub))
                            return Mk(op, 1, x.A[0], x.A[1]);
                        if (y.N == 0 && x.Is(O.Neg))
                            return Mk(op, 1, x.A[0], y);
                    }
                    break;
                case O.Lt:
                case O.Le:
                case O.Gt:
                case O.Ge:
                case O.ULt:
                case O.ULe:
                case O.UGt:
                case O.UGe:
                case O.FLt:
                case O.FLe:
                case O.FGt:
                case O.FGe:
                    if (y.IsNum && y.N <= 1 && !x.IsNum && op is O.UGt or O.ULe or O.ULt or O.UGe && y.N == (op is O.ULt or O.UGe ? 1u : 0u))
                        return Mk(op is O.UGt or O.UGe ? O.Ne : O.Eq, 1, x, Num(0, x.Size));
                    if (x.IsNum && !y.IsNum)
                        return Mk(op switch
                        {
                            O.Lt => O.Gt,
                            O.Le => O.Ge,
                            O.Gt => O.Lt,
                            O.Ge => O.Le,
                            O.ULt => O.UGt,
                            O.ULe => O.UGe,
                            O.UGt => O.ULt,
                            O.UGe => O.ULe,
                            O.FLt => O.FGt,
                            O.FLe => O.FGe,
                            O.FGt => O.FLt,
                            _ => O.FLe
                        }, 1, f, 0, new[] { y, x });
                    break;
                case O.Sel:
                    if (x.IsNum)
                        return x.N != 0 ? y : a[2];
                    if (y.Same(a[2]) && !x.Impure)
                        return y;
                    if (x.Is(O.LNot))
                        return Mk(O.Sel, size, x.A[0], a[2], y);
                    if (y.IsNum && a[2].IsNum && y.N == 1 && a[2].N == 0)
                        return Mk(O.Zext, size, x);
                    if (y.IsNum && a[2].IsNum && y.N == 0 && a[2].N == 1)
                        return Mk(O.Zext, size, Mk(O.LNot, 1, x));
                    break;
                case O.Cond:
                    return Cond((Cc)(int)n, x) ?? Self();
            }
            return Self();
        }
        static (Ex, UInt128) Times(Ex e) => e.Is(O.Mul) && e.A[1].IsNum ? (e.A[0], e.A[1].N) : (e, 1);
        public static bool Truth(Ex e) => e.Op is >= O.Eq and <= O.LNot or O.Cond && e.Size == 1;
        static Ex Flip(Ex x) => x.Op switch
        {
            O.Num => Num(x.N == 0 ? 1 : 0, 1),
            O.LNot => x.A[0],
            O.Eq => Mk(O.Ne, 1, x.A),
            O.Ne => Mk(O.Eq, 1, x.A),
            O.Lt => Mk(O.Ge, 1, x.A),
            O.Ge => Mk(O.Lt, 1, x.A),
            O.Gt => Mk(O.Le, 1, x.A),
            O.Le => Mk(O.Gt, 1, x.A),
            O.ULt => Mk(O.UGe, 1, x.A),
            O.UGe => Mk(O.ULt, 1, x.A),
            O.UGt => Mk(O.ULe, 1, x.A),
            O.ULe => Mk(O.UGt, 1, x.A),
            O.FEq => Mk(O.FNe, 1, !x.F, 0, x.A),
            O.FNe => Mk(O.FEq, 1, !x.F, 0, x.A),
            O.FLt => Mk(O.FGe, 1, !x.F, 0, x.A),
            O.FGe => Mk(O.FLt, 1, !x.F, 0, x.A),
            O.FGt => Mk(O.FLe, 1, !x.F, 0, x.A),
            O.FLe => Mk(O.FGt, 1, !x.F, 0, x.A),
            O.LAnd => Mk(O.LOr, 1, Mk(O.LNot, 1, x.A[0]), Mk(O.LNot, 1, x.A[1])),
            O.LOr => Mk(O.LAnd, 1, Mk(O.LNot, 1, x.A[0]), Mk(O.LNot, 1, x.A[1])),
            O.Cond => Mk(O.Cond, 1, false, x.N ^ 1, x.A),
            _ => null
        };
        /// <summary>What a jump tests, from what set the processor's flags. Null when it can't be said simply.</summary>
        static Ex Cond(Cc c, Ex f)
        {
            if (!f.Is(O.Flags))
                return null;
            Ex a = f.A[0], b = f.A.Length > 1 ? f.A[1] : null;
            Ex C(O o) => Mk(o, 1, a, b);
            Ex Z(O o) => Mk(o, 1, a, Num(0, a.Size));
            Ex R(O o, bool u) => Mk(o, 1, u, 0, new[] { a, b });
            // the old way to test decimals: the flags go into a register first
            if (f.Name == "logic" && a.Is(O.And) && a.A[1].IsNum && a.A[0] is { Op: O.Asm, Name: "flagbits" } w && w.A[0] is { Op: O.Flags, Name: "real" } q)
            {
                Ex T(O o, bool u) => Mk(o, 1, u, 0, q.A);
                switch ((int)a.A[1].N, c)
                {
                    case (0x44, Cc.P):
                        return T(O.FNe, true);
                    case (0x44, Cc.NP):
                        return T(O.FEq, false);
                    case (0x41, Cc.NE):
                        return T(O.FLe, true);
                    case (0x41, Cc.E):
                        return T(O.FGt, false);
                    case (0x41, Cc.P):
                        return T(O.FGt, true);
                    case (0x41, Cc.NP):
                        return Mk(O.LAnd, 1, T(O.FLe, true), Mk(O.LNot, 1, T(O.FNan, false)));
                    case (5, Cc.NP):
                        return T(O.FLt, false);
                    case (5, Cc.P):
                        return T(O.FGe, true);
                    case (1, Cc.NE):
                        return T(O.FLt, true);
                    case (1, Cc.E):
                        return T(O.FGe, false);
                    case (0x40, Cc.NE):
                        return T(O.FEq, true);
                    case (0x40, Cc.E):
                        return T(O.FNe, false);
                }
            }
            switch (f.Name)
            {
                case "cmp":
                    switch (c)
                    {
                        case Cc.E:
                            return C(O.Eq);
                        case Cc.NE:
                            return C(O.Ne);
                        case Cc.L:
                            return C(O.Lt);
                        case Cc.GE:
                            return C(O.Ge);
                        case Cc.LE:
                            return C(O.Le);
                        case Cc.G:
                            return C(O.Gt);
                        case Cc.B:
                            return C(O.ULt);
                        case Cc.AE:
                            return C(O.UGe);
                        case Cc.BE:
                            return C(O.ULe);
                        case Cc.A:
                            return C(O.UGt);
                        case Cc.S:
                            {
                                var d = Mk(O.Sub, a.Size, a, b);
                                return Mk(O.Lt, 1, d, Num(0, a.Size));
                            }
                        case Cc.NS:
                            {
                                var d = Mk(O.Sub, a.Size, a, b);
                                return Mk(O.Ge, 1, d, Num(0, a.Size));
                            }
                    }
                    break;
                case "logic":
                    switch (c)
                    {
                        case Cc.E:
                        case Cc.BE:
                            return Z(O.Eq);
                        case Cc.NE:
                        case Cc.A:
                            return Z(O.Ne);
                        case Cc.S:
                        case Cc.L:
                            return Z(O.Lt);
                        case Cc.NS:
                        case Cc.GE:
                            return Z(O.Ge);
                        case Cc.LE:
                            return Z(O.Le);
                        case Cc.G:
                            return Z(O.Gt);
                        case Cc.B:
                        case Cc.O:
                            return Num(0, 1);
                        case Cc.AE:
                        case Cc.NO:
                            return Num(1, 1);
                    }
                    break;
                case "add":
                    {
                        var r = Mk(O.Add, a.Size, a, b);
                        switch (c)
                        {
                            case Cc.E:
                                return Mk(O.Eq, 1, r, Num(0, a.Size));
                            case Cc.NE:
                                return Mk(O.Ne, 1, r, Num(0, a.Size));
                            case Cc.S:
                                return Mk(O.Lt, 1, r, Num(0, a.Size));
                            case Cc.NS:
                                return Mk(O.Ge, 1, r, Num(0, a.Size));
                            case Cc.B:
                                return Mk(O.ULt, 1, r, b);
                            case Cc.AE:
                                return Mk(O.UGe, 1, r, b);
                        }
                        break;
                    }
                case "result":
                    switch (c)
                    {
                        case Cc.E:
                            return Z(O.Eq);
                        case Cc.NE:
                            return Z(O.Ne);
                        case Cc.S:
                            return Z(O.Lt);
                        case Cc.NS:
                            return Z(O.Ge);
                    }
                    break;
                case "dec":
                    switch (c)
                    {
                        case Cc.E:
                            return C(O.Eq);
                        case Cc.NE:
                            return C(O.Ne);
                        case Cc.L:
                            return C(O.Lt);
                        case Cc.GE:
                            return C(O.Ge);
                        case Cc.LE:
                            return C(O.Le);
                        case Cc.G:
                            return C(O.Gt);
                        case Cc.S:
                            return Mk(O.Lt, 1, Mk(O.Sub, a.Size, a, b), Num(0, a.Size));
                        case Cc.NS:
                            return Mk(O.Ge, 1, Mk(O.Sub, a.Size, a, b), Num(0, a.Size));
                    }
                    break;
                case "umul":
                case "smul":
                    if (c is Cc.O or Cc.B or Cc.NO or Cc.AE)
                    {
                        var o = c is Cc.O or Cc.B ? O.Ne : O.Eq;
                        return f.Name == "umul" ? Mk(o, 1, Mk(O.UMulHi, a.Size, a, b), Num(0, a.Size)) : Mk(o, 1, Mk(O.MulHi, a.Size, a, b), Mk(O.Sar, a.Size, Mk(O.Mul, a.Size, a, b), Num(a.Size * 8 - 1, 1)));
                    }
                    break;
                case "wide": // two halves with a carry between them: everything is about the whole number, only "nothing left" is about the upper half
                    {
                        Ex hi(O o) => Mk(o, 1, f.A[2], Num(0, f.A[2].Size));
                        bool add = f.A[3].N != 0;
                        Ex by = add ? Mk(O.Neg, 8, b) : b;
                        bool said = !add || b.IsNum && b.N != 0 && b.N != 1ul << 63;
                        Ex W(O o) => said ? Mk(o, 1, a, by) : null;
                        var all = Mk(add ? O.Add : O.Sub, 8, a, b);
                        switch (c)
                        {
                            case Cc.E:
                                return hi(O.Eq);
                            case Cc.NE:
                                return hi(O.Ne);
                            case Cc.S:
                                return Mk(O.Lt, 1, all, Num(0, 8));
                            case Cc.NS:
                                return Mk(O.Ge, 1, all, Num(0, 8));
                            case Cc.L:
                                return W(O.Lt);
                            case Cc.GE:
                                return W(O.Ge);
                            case Cc.G:
                                return W(O.Ge) is { } g ? Mk(O.LAnd, 1, hi(O.Ne), g) : null;
                            case Cc.LE:
                                return W(O.Lt) is { } l ? Mk(O.LOr, 1, hi(O.Eq), l) : null;
                            case Cc.B:
                                return Mk(O.ULt, 1, add ? all : a, b);
                            case Cc.AE:
                                return Mk(O.UGe, 1, add ? all : a, b);
                            case Cc.A when !add:
                                return Mk(O.LAnd, 1, hi(O.Ne), C(O.UGe));
                            case Cc.BE when !add:
                                return Mk(O.LOr, 1, hi(O.Eq), C(O.ULt));
                        }
                        break;
                    }
                case "bit":
                    if (c == Cc.B)
                        return Mk(O.Ne, 1, a, Num(0, a.Size));
                    if (c == Cc.AE)
                        return Mk(O.Eq, 1, a, Num(0, a.Size));
                    break;
                case "real":
                    switch (c)
                    {
                        case Cc.E:
                            return R(O.FEq, true);
                        case Cc.NE:
                            return R(O.FNe, false);
                        case Cc.A:
                            return R(O.FGt, false);
                        case Cc.AE:
                            return R(O.FGe, false);
                        case Cc.B:
                            return R(O.FLt, true);
                        case Cc.BE:
                            return R(O.FLe, true);
                        case Cc.P:
                            return R(O.FNan, false);
                        case Cc.NP:
                            return Mk(O.LNot, 1, R(O.FNan, false));
                    }
                    break;
            }
            return null;
        }

        // ---- the instructions that work on several numbers at once ----

        public static int Lane(Ex p) => p.Name.EndsWith("pd") || p.Name is "cvtps2pd" or "cvtdq2pd" ? 8 : 4;
        /// <summary>One lane of a packed operation as an ordinary one, when it is that simple.</summary>
        public static Ex Packed(Ex p, int k)
        {
            int w = Lane(p);
            Ex L(Ex e, int i, int size) => i == 0 ? Low(e, size) : Low(Mk(O.Shr, 16, e, Num(i * size * 8, 1)), size);
            Ex a = p.A[0], b = p.A.Length > 1 ? p.A[1] : null;
            if (a.Size != 16 || b != null && b.Size != 16)
                return null;
            switch (p.Name)
            {
                case "addps":
                case "addpd":
                    return Mk(O.FAdd, w, L(a, k, w), L(b, k, w));
                case "subps":
                case "subpd":
                    return Mk(O.FSub, w, L(a, k, w), L(b, k, w));
                case "mulps":
                case "mulpd":
                    return Mk(O.FMul, w, L(a, k, w), L(b, k, w));
                case "divps":
                case "divpd":
                    return Mk(O.FDiv, w, L(a, k, w), L(b, k, w));
                case "minps":
                case "minpd":
                    return Mk(O.FMin, w, L(a, k, w), L(b, k, w));
                case "maxps":
                case "maxpd":
                    return Mk(O.FMax, w, L(a, k, w), L(b, k, w));
                case "sqrtps":
                case "sqrtpd":
                    return Mk(O.FSqrt, w, L(a, k, w));
                case "cvtdq2ps":
                    return Mk(O.I2F, 4, L(a, k, 4));
                case "cvttps2dq":
                    return Mk(O.F2I, 4, L(a, k, 4));
                case "cvtps2pd":
                    return k < 2 ? Mk(O.F2F, 8, L(a, k, 4)) : null;
                case "cvtdq2pd":
                    return k < 2 ? Mk(O.I2F, 8, L(a, k, 4)) : null;
                case "cvtpd2ps":
                    return k < 2 ? Mk(O.F2F, 4, L(a, k, 8)) : Num(0, 4);
                case "paddd":
                    return Mk(O.Add, 4, L(a, k, 4), L(b, k, 4));
                case "psubd":
                    return Mk(O.Sub, 4, L(a, k, 4), L(b, k, 4));
                case "unpcklps":
                case "punpckldq":
                    return L(k % 2 == 0 ? a : b, k / 2, 4);
                case "unpckhps":
                    return L(k % 2 == 0 ? a : b, 2 + k / 2, 4);
                case "unpcklpd":
                    return L(k == 0 ? a : b, 0, 8);
                case "unpckhpd":
                    return L(k == 0 ? a : b, 1, 8);
                case "shufps":
                    {
                        int s = (int)p.N >> k * 2 & 3;
                        return L(k < 2 ? a : b, s, 4);
                    }
                case "pshufd":
                    return L(a, (int)p.N >> k * 2 & 3, 4);
                case "movlhps":
                    return L(k < 2 ? a : b, k % 2, 4);
                case "movhlps":
                    return L(k < 2 ? b : a, k < 2 ? 2 + k : k, 4);
            }
            return null;
        }
    }

    /// <summary>A variable of the pseudocode. While it is worked out, every assignment has its own; those that meet again become one.</summary>
    public sealed class Va
    {
        public int Key, Ver, Size; public string Name; public bool Real, Entry, Joined, Kept; Va up; public Va Root
        {
            get
            {
                var r = this;
                while (r.up != null)
                    r = r.up;
                if (up != null && up != r)
                    up = r;
                return r;
            }
        }
        public static void Join(Va a, Va b)
        {
            a = a.Root;
            b = b.Root;
            a.Joined = b.Joined = true;
            if (a == b)
                return;
            if (b.Entry && !a.Entry)
                (a, b) = (b, a);
            b.up = a;
            a.Size = Math.Max(a.Size, b.Size);
        }
        public override string ToString() => Root.Name ?? $"k{Key}_{Ver}";
    }

    /// <summary>What the operations do to numbers. Used to work out constants, and by the tests to run pseudocode against the real code.</summary>
    public static class Sums
    {
        static Int128 S(UInt128 v, int size) => size >= 16 ? (Int128)v : (Int128)(v << 128 - size * 8) >> 128 - size * 8;
        public static double Real(UInt128 v, int size) => size == 4 ? BitConverter.UInt32BitsToSingle((uint)v) : BitConverter.UInt64BitsToDouble((ulong)v); public static UInt128 Bits(double d, int size) => size == 4 ? BitConverter.SingleToUInt32Bits((float)d) : BitConverter.DoubleToUInt64Bits(d);
        public static UInt128 Do(O op, int size, bool f, UInt128 a, UInt128 b, int from, UInt128? c)
        {
            UInt128 m = Ex.Mask(size);
            UInt128 B(bool t) => t ? 1u : 0u;
            double x = 0, y = 0;
            if (op is >= O.FAdd and <= O.FAbs or O.F2I or O.F2IR or O.F2F or >= O.FEq and <= O.FNan)
            {
                x = Real(a, from);
                y = Real(b, from);
            }
            bool nan = double.IsNaN(x) || double.IsNaN(y);
            int k = (int)(b & 255);
            switch (op)
            {
                case O.Low:
                case O.Zext:
                    return a & m;
                case O.Sext:
                    return (UInt128)S(a, from) & m;
                case O.Add:
                    return a + b & m;
                case O.Sub:
                    return a - b & m;
                case O.Mul:
                    return a * b & m;
                case O.And:
                    return a & b;
                case O.Or:
                    return a | b;
                case O.Xor:
                    return a ^ b;
                case O.Neg:
                    return 0 - a & m;
                case O.Not:
                    return ~a & m;
                case O.Shl:
                    return k >= size * 8 ? 0 : a << k & m;
                case O.Shr:
                    return k >= size * 8 ? 0 : a >> k;
                case O.Sar:
                    return (UInt128)(S(a, size) >> Math.Min(k, size * 8 - 1)) & m;
                case O.Rol:
                    k %= size * 8;
                    return k == 0 ? a : (a << k | a >> size * 8 - k) & m;
                case O.Ror:
                    k %= size * 8;
                    return k == 0 ? a : (a >> k | a << size * 8 - k) & m;
                case O.Div:
                    return (UInt128)(S(a, size) / S(b, size)) & m;
                case O.Mod:
                    return (UInt128)(S(a, size) % S(b, size)) & m;
                case O.UDiv:
                    return a / b;
                case O.UMod:
                    return a % b;
                case O.MulHi:
                    return (UInt128)(S(a, size) * S(b, size) >> size * 8) & m;
                case O.UMulHi:
                    return a * b >> size * 8 & m;
                case O.IDiv:
                case O.IMod:
                    {
                        var n = S(a << size * 8 | b, size * 2);
                        var d = S(c.Value, size);
                        return (UInt128)(op == O.IDiv ? n / d : n % d) & m;
                    }
                case O.UDiv2:
                    return (a << size * 8 | b) / c.Value & m;
                case O.UMod2:
                    return (a << size * 8 | b) % c.Value & m;
                case O.FAdd:
                    return Bits(x + y, size);
                case O.FSub:
                    return Bits(x - y, size);
                case O.FMul:
                    return Bits(x * y, size);
                case O.FDiv:
                    return Bits(x / y, size);
                case O.FMin:
                    return Bits(x < y ? x : y, size);
                case O.FMax:
                    return Bits(x > y ? x : y, size);
                case O.FSqrt:
                    return Bits(Math.Sqrt(x), size);
                case O.FNeg:
                    return a ^ UInt128.One << size * 8 - 1;
                case O.FAbs:
                    return a & ~(UInt128.One << size * 8 - 1);
                case O.I2F:
                    return size == 4 ? BitConverter.SingleToUInt32Bits((float)(long)S(a, from)) : Bits((double)(long)S(a, from), 8);
                case O.F2F:
                    return Bits(x, size);
                case O.F2I:
                case O.F2IR:
                    {
                        if (op == O.F2IR)
                            x = Math.Round(x, MidpointRounding.ToEven);
                        double lim = size == 4 ? 2147483648.0 : 9223372036854775808.0;
                        return double.IsNaN(x) || x >= lim || x < -lim - (size == 4 ? 0.999999 : 0) ? UInt128.One << size * 8 - 1 : (UInt128)(Int128)(long)x & m;
                    }
                case O.Eq:
                    return B(a == b);
                case O.Ne:
                    return B(a != b);
                case O.Lt:
                    return B(S(a, from) < S(b, from));
                case O.Le:
                    return B(S(a, from) <= S(b, from));
                case O.Gt:
                    return B(S(a, from) > S(b, from));
                case O.Ge:
                    return B(S(a, from) >= S(b, from));
                case O.ULt:
                    return B(a < b);
                case O.ULe:
                    return B(a <= b);
                case O.UGt:
                    return B(a > b);
                case O.UGe:
                    return B(a >= b);
                case O.FNan:
                    return B(nan);
                case O.FEq:
                    return B(nan ? f : x == y);
                case O.FNe:
                    return B(nan ? f : x != y);
                case O.FLt:
                    return B(nan ? f : x < y);
                case O.FLe:
                    return B(nan ? f : x <= y);
                case O.FGt:
                    return B(nan ? f : x > y);
                case O.FGe:
                    return B(nan ? f : x >= y);
            }
            throw new NotSupportedException(op.ToString());
        }
    }
}
