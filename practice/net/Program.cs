using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Arena
{
    public enum Mood
    {
        Calm = 1, Angry = 7, Asleep = 40
    }
    public abstract class Body
    {
        public int Health = 100; public float Speed = 4.5f; public string Name; public Mood Mood = Mood.Calm; public abstract int Armor();
    }
    public class Player : Body
    {
        public List<Mood> Known = new List<Mood>(); [MethodImpl(MethodImplOptions.NoInlining)]
        public void UnlockMood(Mood which)
        {
            if (!Known.Contains(which))
                Known.Add(which);
        }
        public double Gold = 250; public bool Shielded; public Enemy Target; public List<int> Bag = new List<int> { 3, 5 }; public Dictionary<Mood, double> Stats = new Dictionary<Mood, double> { [Mood.Calm] = 1.5, [Mood.Angry] = 3 }; public Spot[] Way = { new Spot { X = 1, Room = 7 }, new Spot { Y = 2.5f, Room = 8 } }; public Enemy[] Pack = { null, new Enemy { Name = "Bat" } }; public static Player Current; public static int Deaths = 2;
        public override int Armor() => 3; int layers = 4; public int Depth
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => layers * 10; [MethodImpl(MethodImplOptions.NoInlining)]
            set => layers = value / 10;
        }
        public Enemy Rival
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => Target;
        }
        public string Motto
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => "on " + Name;
        }
        // numbers worked out anew each time, with more than one way out
        [MethodImpl(MethodImplOptions.NoInlining)]
        public float GetMoveSpeed(bool wet)
        {
            if (wet)
                return Speed * 0.5f;
            if (Shielded)
                return Speed + 1;
            return Speed * (Health > 50 ? 2f : 1f);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public double CalcLuck(int by)
        {
            if (by < 0)
                return -1.5;
            double o = 0.25;
            for (int i = 0; i < by; i++)
                o += 0.25;
            return o;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int GetMaxHealth(int level)
        {
            switch (level)
            {
                case 0:
                    return 100;
                case 1:
                    return 150;
                case 2:
                    return 210;
                case 3:
                    return 300;
                default:
                    return 300 + 10 * level;
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)] public long CountScore(int n) => n < 1 ? 0 : 5000000000L + n;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int Hurt(int amount, float weak)
        {
            if (Shielded)
                return 0;
            int real = (int)(amount * weak) - Armor();
            if (real < 1)
                real = 1;
            Health -= real;
            if (Health <= 0)
            {
                Health = 0;
                Die("hurt");
            }
            return real;
        }
        // never run before "ready", so .NET still has its first, quick version of these
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int Rest(int hours, float deep)
        {
            int got = hours * 2 + (int)deep;
            got += hours * Bag.Count;
            return got;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int Nap(int hours, float deep)
        {
            int got = hours * 3 + (int)deep;
            got += hours * Bag.Count;
            return got;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Die(string why)
        {
            Deaths++;
            Mood = Mood.Asleep;
            Target = null;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void AddGold(int amount, Player to)
        {
            to.Gold += amount;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SetGodMode(bool on)
        {
            Shielded = on;
        }
    }
    public class Enemy : Body
    {
        public override int Armor() => 9;
    }
    /// <summary>One that never comes: for cheats that find nobody to work on.</summary>
    public class Boss : Body
    {
        public override int Armor() => 90;
    }
    /// <summary>Values that are things of their own and shared between scripts, as many games do it. One is plain, one is scrambled.</summary>
    public class SharedValue
    {
        public int _value;
    }
    public struct Hidden
    {
        public int Key, Off;
    }
    public class SharedHidden
    {
        public Hidden _value; [MethodImpl(MethodImplOptions.NoInlining)]
        public void Increase(int by)
        {
            _value.Off = ((_value.Off ^ _value.Key) + by) ^ _value.Key;
        }
        public int Now() => _value.Off ^ _value.Key;
    }
    public class Wallet
    {
        public static Wallet Mine; public SharedValue coinsRef = new SharedValue { _value = 20 }; public SharedHidden creditsRef = new SharedHidden { _value = new Hidden { Key = 0x5A5A, Off = 0x5A5A ^ 30 } }; public bool modGiant, modSlippery, modNight; public float modPlayerSize = 1;
    }
    /// <summary>One class for every stat, as many games have it: what each one is, only its id says.</summary>
    public class StatId
    {
        public string Key;
    }
    public class RangeStat
    {
        public StatId id; public int current, max; public static List<RangeStat> All = new List<RangeStat>(); static void Make(string key, int now, int max) => All.Add(new RangeStat { id = new StatId { Key = key }, current = now, max = max }); public static void Fill()
        {
            Make("Fervour", 30, 60);
            Make("Guilt", 5, 9);
            Make("Flasks", 1, 3);
            Sheet.Hero = new Sheet { stats = new List<RangeStat>(All) };
            Make("Health", 40, 100);
            Sheet.Hero.stats.Add(All[3]);
            Make("Health", 70, 70);
            Sheet.Foe = new Sheet { stats = new List<RangeStat> { All[4] } };
        }
    }
    /// <summary>What it is stands in another object, as games keep it: the thing itself and its description.</summary>
    public class Thing
    {
        public string Name;
    }
    public class Weapon
    {
        public Thing data; public int ammo;
    }
    public class Potion
    {
        public int left;
    }
    public struct Slot
    {
        public Thing item; public int count;
    }
    public class Crate
    {
        public int nails;
    }
    /// <summary>What someone carries, kept in all the ways games do it.</summary>
    public class Backpack
    {
        static readonly Thing bow = new Thing { Name = "Bow" }, sword = new Thing { Name = "Sword" }, rope = new Thing { Name = "Rope" }; public static Backpack Mine = new Backpack();
        public List<Weapon> weapons = new List<Weapon> { new Weapon { data = sword, ammo = 64101 }, new Weapon { data = bow, ammo = 64102 } }; public Slot[] slots = { new Slot { item = rope, count = 64103 }, new Slot { item = bow, count = 64104 } };
        public List<object> mixed = new List<object> { new Crate { nails = 1 }, new Potion { left = 64105 }, new Crate { nails = 64106 } }; public Dictionary<Thing, int> many = new Dictionary<Thing, int> { [sword] = 1, [rope] = 64107 };
        public static void Shuffle()
        {
            Mine.weapons.Reverse();
            Array.Reverse(Mine.slots);
            Mine.mixed.Insert(0, new Crate());
        }
    }
    public class Sheet
    {
        public static Sheet Hero, Foe; public List<RangeStat> stats;
    }
    /// <summary>What makers leave behind, and one of it does harm.</summary>
    public class CheatMenu
    {
        public static CheatMenu One = new CheatMenu(); public int Wiped; [MethodImpl(MethodImplOptions.NoInlining)]
        public void ClearSaveData()
        {
            Wiped++;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GiveGold(int amount)
        {
            Player.Current.Gold += amount;
        }
    }
    public struct Spot
    {
        public float X, Y; public int Room;
    }
    /// <summary>The game only uses Half, once, so .NET knows the class: PCEngine calls the rest.</summary>
    public static class Asked
    {
        public static string Greet(string who, Mood mood, bool loud) => (loud ? "HELLO " : "hello ") + who + ", " + mood; public static Spot Step(Spot from, float by) => new Spot { X = from.X + by, Y = from.Y - by, Room = from.Room + 1 };
        public static Enemy Foe(Player of) => of?.Target; public static double Half(long n) => n / 2.0; public static int Fail(int n) => throw new InvalidOperationException("no " + n + " left"); public static int Unused(int n)
        {
            int all = 0;
            for (int i = 0; i < n; i++)
                all += i * 3;
            return all;
        }
    }
    /// <summary>There is one, and no static field leads to it.</summary>
    public class Stage
    {
        public int Round = 7; public Enemy Guest;
    }
    /// <summary>An object with rubbish before it, and the tidying that moves it down over that.</summary>
    static class Tidying
    {
        static byte[] rubbish; static Enemy[] lot;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Enemy Fresh()
        {
            lot = new Enemy[3];
            for (int i = 0; i < lot.Length; i++)
            {
                for (int k = 0; k < 50; k++)
                    rubbish = new byte[1000];
                lot[i] = new Enemy { Health = 500 + i };
            }
            return lot[1];
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int Health(Enemy of) => of.Health;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Tidy() => GC.Collect(2, GCCollectionMode.Forced, true, true);
    }
    /// <summary>A window nobody sees, with the thread it belongs to: calls from outside have to arrive there.</summary>
    static class Screen
    {
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int more, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr module, IntPtr arg);
        [DllImport("user32")] static extern int GetMessage(byte[] m, IntPtr window, int from, int to);
        [DllImport("user32")] static extern IntPtr DispatchMessage(byte[] m);
        static int own;
        public static void Open()
        {
            var t = new Thread(() =>
            {
                own = Environment.CurrentManagedThreadId;
                for (int k = 0; k < 50; k++)
                    GC.KeepAlive(new byte[1000]);
                var stage = new Stage();
                CreateWindowEx(0, "STATIC", "Arena", 0, 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                for (var m = new byte[64]; GetMessage(m, IntPtr.Zero, 0, 0) > 0;)
                    DispatchMessage(m);
                GC.KeepAlive(stage);
            })
            {
                IsBackground = true
            };
            t.Start();
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool RightThread() => Environment.CurrentManagedThreadId == own;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int Slow()
        {
            slow++;
            Thread.Sleep(2500);
            return slow;
        }
        static int slow;
    }
    static class Program
    {
        static void Main()
        {
            var p = Player.Current = new Player { Name = "Hero", Target = new Enemy { Name = "Slime", Mood = Mood.Angry } };
            for (int i = 0; i < 100000; i++)
            {
                p.Hurt(5, 1);
                p.Health = 100;
            }
            p.Shielded = false;
            p.Die("");
            p.Mood = Mood.Calm;
            Player.Deaths = 2;
            p.Target = new Enemy { Name = "Slime", Mood = Mood.Angry };
            System.Threading.Thread.Sleep(300);
            for (int i = 0; i < 100000; i++)
            {
                p.Hurt(5, 1);
                p.Health = 100;
            }
            Asked.Half(2);
            CheatMenu.One.Wiped = 0;
            RangeStat.Fill();
            Backpack.Mine.ToString();
            Wallet.Mine = new Wallet();
            Wallet.Mine.creditsRef.Increase(0);
            GC.KeepAlive(typeof(Boss));
            Screen.Open();
            Screen.RightThread();
            Tidying.Health(Tidying.Fresh());
            Console.WriteLine("ready");
            string l;
            while ((l = Console.ReadLine()) != null)
            {
                if (l == "hurt")
                    p.Hurt(20, 1.5f);
                if (l == "heal")
                    p.Health = 100;
                if (l == "shuffle")
                    Backpack.Shuffle();
                if (l == "rest")
                {
                    Console.WriteLine("rest " + p.Rest(2, 1) + " nap " + p.Nap(2, 1));
                    continue;
                }
                if (l == "many")
                {
                    for (int k = 0; k < 10; k++)
                    {
                        for (int i = 0; i < 60; i++)
                        {
                            p.Rest(2, 1);
                            p.Nap(2, 1);
                        }
                        System.Threading.Thread.Sleep(250);
                    }
                }
                Console.WriteLine(p.Health + " " + Player.Deaths);
            }
            GC.KeepAlive(p);
        }
    }
}
