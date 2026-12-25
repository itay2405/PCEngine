using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Arena
{
    public enum Mood { Calm = 1, Angry = 7, Asleep = 40 }
    public abstract class Body { public int Health = 100; public float Speed = 4.5f; public string Name; public Mood Mood = Mood.Calm; public abstract int Armor(); }
    public class Player : Body
    {
        public double Gold = 250; public bool Shielded; public Enemy Target; public List<int> Bag = new List<int> { 3, 5 }; public Dictionary<Mood, double> Stats = new Dictionary<Mood, double> { [Mood.Calm] = 1.5, [Mood.Angry] = 3 }; public Spot[] Way = { new Spot { X = 1, Room = 7 }, new Spot { Y = 2.5f, Room = 8 } }; public Enemy[] Pack = { null, new Enemy { Name = "Bat" } }; public static Player Current; public static int Deaths = 2;
        public override int Armor() => 3;
        [MethodImpl(MethodImplOptions.NoInlining)] public int Hurt(int amount, float weak) { if (Shielded) return 0; int real = (int)(amount * weak) - Armor(); if (real < 1) real = 1; Health -= real; if (Health <= 0) { Health = 0; Die("hurt"); } return real; }
        // never run before "ready", so .NET still has its first, quick version of these
        [MethodImpl(MethodImplOptions.NoInlining)] public int Rest(int hours, float deep) { int got = hours * 2 + (int)deep; got += hours * Bag.Count; return got; }
        [MethodImpl(MethodImplOptions.NoInlining)] public int Nap(int hours, float deep) { int got = hours * 3 + (int)deep; got += hours * Bag.Count; return got; }
        [MethodImpl(MethodImplOptions.NoInlining)] public void Die(string why) { Deaths++; Mood = Mood.Asleep; Target = null; } [MethodImpl(MethodImplOptions.NoInlining)] public void AddGold(int amount, Player to) { to.Gold += amount; } [MethodImpl(MethodImplOptions.NoInlining)] public void SetGodMode(bool on) { Shielded = on; }
    }
    public class Enemy : Body { public override int Armor() => 9; }
    public struct Spot { public float X, Y; public int Room; }
    /// <summary>The game only uses Half, once, so .NET knows the class: PCEngine calls the rest.</summary>
    public static class Asked
    {
        public static string Greet(string who, Mood mood, bool loud) => (loud ? "HELLO " : "hello ") + who + ", " + mood; public static Spot Step(Spot from, float by) => new Spot { X = from.X + by, Y = from.Y - by, Room = from.Room + 1 };
        public static Enemy Foe(Player of) => of?.Target; public static double Half(long n) => n / 2.0; public static int Fail(int n) => throw new InvalidOperationException("no " + n + " left"); public static int Unused(int n) { int all = 0; for (int i = 0; i < n; i++) all += i * 3; return all; }
    }
    static class Program
    {
        static void Main()
        {
            var p = Player.Current = new Player { Name = "Hero", Target = new Enemy { Name = "Slime", Mood = Mood.Angry } }; for (int i = 0; i < 100000; i++) { p.Hurt(5, 1); p.Health = 100; } p.Shielded = false; p.Die(""); p.Mood = Mood.Calm; Player.Deaths = 2; p.Target = new Enemy { Name = "Slime", Mood = Mood.Angry };
            System.Threading.Thread.Sleep(300); for (int i = 0; i < 100000; i++) { p.Hurt(5, 1); p.Health = 100; }
            Asked.Half(2); Console.WriteLine("ready"); string l; while ((l = Console.ReadLine()) != null) { if (l == "hurt") p.Hurt(20, 1.5f); if (l == "heal") p.Health = 100; if (l == "rest") { Console.WriteLine("rest " + p.Rest(2, 1) + " nap " + p.Nap(2, 1)); continue; } if (l == "many") { for (int k = 0; k < 10; k++) { for (int i = 0; i < 60; i++) { p.Rest(2, 1); p.Nap(2, 1); } System.Threading.Thread.Sleep(250); } } Console.WriteLine(p.Health + " " + Player.Deaths); } GC.KeepAlive(p);
        }
    }
}
