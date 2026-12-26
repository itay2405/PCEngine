using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>
    /// .NET makes a function again, better and somewhere else, once the game runs it often. What was changed in the old code then does nothing,
    /// without a word. This looks whether that happened to something PCEngine changed, and changes the new code the same way.
    /// </summary>
    public partial class Session
    {
        DateTime looked; bool looking;
        void Follow()
        {
            if (looking || (DateTime.UtcNow - looked).TotalSeconds < 1 || Shapes?.Engine is not { Moves: true } e || Game is not { } p)
                return;
            var ask = Changes.Where(c => c.Method != null).Select(c => (c.Method, c.At, (object)c)).Concat(Scripts.Where(s => s.On).SelectMany(s => s.Through.Select(t => (t.m, t.at, (object)s)))).ToList();
            if (ask.Count == 0)
                return;
            looking = true;
            Task.Run(() => ask.Where(x => { try { return e.Compile(x.Item1) is var now && now != 0 && now != x.Item2; } catch (BadAddress) { return false; } }).ToList()).ContinueWith(t => ui.BeginInvoke(() =>
            {
                looking = false;
                looked = DateTime.UtcNow;
                if (Game != p || t.IsFaulted || t.Result.Count == 0)
                    return;
                e.Forget();
                ReadCalls();
                foreach (var (m, _, what) in t.Result.DistinctBy(x => x.Item3))
                {
                    var name = m.Owner + "." + m.Name;
                    if (what is Change c && Changes.Contains(c))
                    {
                        PutBack(c);
                        try
                        {
                            if (Code.Function(p, m.Code) is var f && f.end - m.Code < c.Length)
                                Say($"The game made {name} again, and the new code is too small for \"{c.Name}\". The change is off.");
                            else
                            {
                                Replace(m.Code, c.Patch.Now, c.Name);
                                Changes[^1].Method = m;
                            }
                        }
                        catch (Exception x) when (x is BadAddress or InvalidOperationException) { Say(x.Message); }
                    }
                    if (what is SavedScript { On: true } s)
                    {
                        s.On = false;
                        s.On = true;
                        if (!s.On)
                            Say($"The game made {name} again, and \"{s.Name}\" doesn't fit the new code, so it's off. Make the hook again.");
                    }
                }
                Remade?.Invoke();
            }));
        }
        /// <summary>Changes were carried over to code the game made again.</summary>
        public event Action Remade;
    }
}
