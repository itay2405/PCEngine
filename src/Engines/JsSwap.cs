using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PCEngine
{
    public sealed partial class JsView
    {
        JsonElement Every(string proto)
        {
            var o = Good(link.Send("Runtime.evaluate", new
            {
                expression = proto + ".prototype"
            }));
            var l = link.Send("Runtime.queryObjects", new
            {
                prototypeObjectId = o.GetProperty("objectId").GetString()
            }, 20000).GetProperty("objects");
            Drop(o);
            return l;
        }

        /// <summary>The places where two texts differ, as whole lines.</summary>
        static List<(int a, int aEnd, int b, int bEnd)> Hunks(string was, string now)
        {
            string[] x = was.Split('\n'), y = now.Split('\n');
            int[] Starts(string[] l)
            {
                var s = new int[l.Length + 1];
                for (int i = 0; i < l.Length; i++)
                    s[i + 1] = s[i] + l[i].Length + 1;
                return s;
            }
            int[] sx = Starts(x), sy = Starts(y);
            return Laid.Rows(x, y).Select(r => (sx[r.a], r.aEnd > r.a ? sx[r.aEnd] - 1 : sx[r.a], sy[r.b], r.bEnd > r.b ? sy[r.bEnd] - 1 : sy[r.b])).ToList();
        }

        /// <summary>
        /// The newest browsers can't exchange a script's text any more. So each changed function is made anew where it was first made: a call of it is stopped before it does anything, the new one is written there,
        /// which makes it see the same variables, and the call is cancelled. Then whatever held the old one gets the new one.
        /// </summary>
        string Swap(string s, string was, string text, List<(int a, int aEnd, int b, int bEnd)> hunks, bool laid, Func<int, int> shown)
        {
            var functions = Every("Function");
            try
            {
                var spots = hunks.Select(h => { int a = h.a, e = h.aEnd; while (a < e && char.IsWhiteSpace(was[a])) a++; while (e > a && char.IsWhiteSpace(was[e - 1])) e--; return new[] { a, Math.Max(e, a) }; }).ToArray();
                var where = Ask("around", functions, was, spots);
                var jobs = new SortedDictionary<int, (int length, int grew)>();
                for (int i = 0; i < hunks.Count; i++)
                {
                    var w = where[i];
                    if (w.ValueKind != JsonValueKind.Array)
                        return $"Line {shown(Math.Min(hunks[i].b + (laid && hunks[i].b < text.Length && text[hunks[i].b] == '\n' ? 1 : 0), text.Length))}: only what is inside a function can change while the game runs.";
                    if (w[2].GetInt32() == 1)
                        return $"Line {shown(Math.Min(hunks[i].b + (laid && hunks[i].b < text.Length && text[hunks[i].b] == '\n' ? 1 : 0), text.Length))}: in this version of the browser only a class's functions can change, not its fields or constructor.";
                    int at = w[0].GetInt32();
                    var j = jobs.GetValueOrDefault(at);
                    jobs[at] = (w[1].GetInt32(), j.grew + (hunks[i].bEnd - hunks[i].b) - (hunks[i].aEnd - hunks[i].a) + Edge(hunks[i]));
                }
                int Edge((int a, int aEnd, int b, int bEnd) h) => laid ? 0 : h.aEnd == h.a && h.bEnd > h.b ? 1 : h.aEnd > h.a && h.bEnd == h.b ? -1 : 0; // a whole line more or less takes its end of line along
                foreach (var at in jobs.Keys.ToList())
                    if (jobs.Any(o => o.Key < at && o.Key + o.Value.length >= at + jobs[at].length))
                    {
                        var up = jobs.First(o => o.Key < at && o.Key + o.Value.length >= at + jobs[at].length).Key;
                        jobs[up] = (jobs[up].length, jobs[up].grew + jobs[at].grew);
                        jobs.Remove(at);
                    } // one inside another that changes anyway
                int moved = 0;
                var made = new List<(string old, string now, bool plain, int at)>();
                foreach (var (at, j) in jobs)
                {
                    var old = was.Substring(at, j.length);
                    var now = text.Substring(at + moved, j.length + j.grew);
                    made.Add((old, now, Regex.IsMatch(old, @"^(async\s+)?(function\b|\([^)]*\)\s*=>|[\w$]+\s*=>)"), at + moved));
                    moved += j.grew;
                }
                foreach (var (_, now, plain, at) in made)
                {
                    var c = link.Send("Runtime.compileScript", new
                    {
                        expression = Whole(now, plain),
                        sourceURL = "",
                        persistScript = false
                    });
                    if (c.TryGetProperty("exceptionDetails", out var x))
                        return $"Line {shown(at + Place(now, x.GetProperty("lineNumber").GetInt32(), x.GetProperty("columnNumber").GetInt32(), plain ? 1 : 2))}: {(x.TryGetProperty("exception", out var e) && e.TryGetProperty("description", out var d) ? d.GetString().Split('\n')[0] : x.GetProperty("text").GetString())}";
                }
                var things = Every("Object");
                try
                {
                    foreach (var (old, now, plain, at) in made)
                    {
                        int put = 0;
                        foreach (int id in Ask("same", functions, old).EnumerateArray().Select(e => e.GetInt32()).ToList())
                        {
                            var (f, bound) = Remake(id, old, now, plain);
                            put += Ask("swap", things, id, f).GetInt32() + (bound ? 1 : 0);
                            Drop(f);
                        }
                        if (put == 0)
                            return $"Line {shown(at)}: the game holds on to this function in a way that can't be reached, so it goes on using the old one.";
                    }
                }
                finally { Drop(things); }
            }
            finally { Drop(functions); }
            Changed(s, was, text);
            return null;
        }
        /// <summary>Where a line and column are in a text; the first line may have something before it that isn't part of the text.</summary>
        static int Place(string t, int line, int column, int extra = 0)
        {
            int at = 0;
            for (int i = 0; i < line; i++)
            {
                int n = t.IndexOf('\n', at);
                if (n < 0)
                    break;
                at = n + 1;
            }
            return Math.Clamp(at + column - (line == 0 ? extra : 0), 0, t.Length);
        }
        static string Whole(string f, bool plain) => plain ? $"({f}\n)" : $"({{{f}\n}})"; // a class's function only stands inside braces

        /// <summary>One new function, made inside the scope of the one it takes the place of; and whether the name it goes by there leads to it now.</summary>
        (JsonElement f, bool bound) Remake(int id, string old, string now, bool plain)
        {
            var f = Do("at", false, id);
            var fid = f.GetProperty("objectId").GetString();
            var parts = fid.Split('.');
            if (parts.Length < 3)
                throw new NotSupportedException("PCEngine doesn't know this version of the browser.");
            string frame = $"{parts[0]}.{parts[1]}.0", name = Regex.Match(old, @"^(?:async\s+)?function\s*\*?\s*([\w$]+)") is { Success: true } m ? m.Groups[1].Value : null;
            // the name is only given to the new one when it really means the old one there. "super" looks where the function sits, so the new one gets the same parent
            string js = "(()=>{const pceNew=" + Whole(now, plain) + ";let pceBound=false;" + (name == null ? "" : $"try{{if(typeof {name}=='function'&&Function.prototype.toString.call({name})==={JsonSerializer.Serialize(old)}){{{name}=pceNew;pceBound={name}===pceNew}}}}catch(e){{}}") + "return{f:pceNew,bound:pceBound}})()";
            if (link.Mine is { } mine && Quietly(fid, js, mine) is { } quiet)
                return Placed(f, quiet, id, plain);
            // "resume" and its kind overtake the other commands on their way to the page, so it may only be sent once the page really stands still
            var bp = link.Send("Debugger.setBreakpointOnFunctionCall", new
            {
                objectId = fid
            }).GetProperty("breakpointId").GetString();
            JsonElement r;
            try
            {
                (string, object) go = ("Debugger.setSkipAllPauses", new
                {
                    skip = false
                }), call = ("Runtime.callFunctionOn", new
                {
                    objectId = helper,
                    functionDeclaration = "function(f){try{f.call(undefined)}catch(e){}}",
                    arguments = new[] { new { objectId = fid } }
                }), make = ("Debugger.evaluateOnCallFrame", new
                {
                    callFrameId = frame,
                    expression = js
                });
                if (link.Go != null)
                {
                    r = link.Together(8000, go, call, make, ("Debugger.evaluateOnCallFrame", new
                    {
                        callFrameId = frame,
                        expression = link.Go
                    }))[2];
                    if (r.TryGetProperty("x", out var why))
                        throw new NotSupportedException("The new function couldn't be put in: " + why.GetString());
                }
                else
                {
                    link.Send(go.Item1, go.Item2);
                    link.Post(call.Item1, call.Item2);
                    try
                    {
                        r = link.Send(make.Item1, make.Item2);
                    }
                    finally { link.Send("Debugger.resume", new { terminateOnResume = true }); }
                }
            }
            finally { link.Send("Debugger.setSkipAllPauses", new { skip = true }); link.Send("Debugger.removeBreakpoint", new { breakpointId = bp }); }
            return Placed(f, Good(r), id, plain);
        }
        /// <summary>
        /// NW.js: the page can't be stopped and cancelled from outside. So the new function is made while the browser asks whether to stop at the start of the old one, and that question takes longer than the call is allowed to:
        /// nothing of the old function runs. Null in versions that don't ask; the old function then runs once.
        /// </summary>
        JsonElement? Quietly(string fid, string js, string mine)
        {
            string bp;
            try
            {
                bp = link.Send("Debugger.setBreakpointOnFunctionCall", new
                {
                    objectId = fid,
                    condition = $"(function(m){{if(m.did)return false;m.did=1;try{{m.made={js}}}catch(e){{m.made={{x:String(e)}}}}for(var t=Date.now();Date.now()-t<450;);return false}})({mine})"
                }).GetProperty("breakpointId").GetString();
            }
            catch (NotSupportedException) { return null; }
            try
            {
                Drop(link.Send("Runtime.callFunctionOn", new
                {
                    objectId = helper,
                    functionDeclaration = $"function(f){{{mine}.old=f}}",
                    arguments = new[] { new { objectId = fid } }
                }).GetProperty("result"));
                link.Together(8000, ("Debugger.setSkipAllPauses", new
                {
                    skip = false
                }), ("Runtime.evaluate", new
                {
                    expression = $"{mine}.old.call(undefined)",
                    timeout = 300
                }));
            }
            finally { link.Send("Debugger.setSkipAllPauses", new { skip = true }); link.Send("Debugger.removeBreakpoint", new { breakpointId = bp }); }
            var r = link.Send("Runtime.evaluate", new
            {
                expression = $"(function(m){{var r=m.made;delete m.made;delete m.did;delete m.old;return r}})({mine})"
            });
            r = Good(r);
            if (!r.TryGetProperty("objectId", out var o))
                return null;
            var x = Good(link.Send("Runtime.callFunctionOn", new
            {
                objectId = o.GetString(),
                functionDeclaration = "function(){return this.x||''}",
                returnByValue = true
            })).GetProperty("value").GetString();
            return x == "" ? r : throw new NotSupportedException("The new function couldn't be put in: " + x);
        }
        /// <summary>The new function out of what was made for it, sitting where the old one sat.</summary>
        (JsonElement f, bool bound) Placed(JsonElement f, JsonElement r, int id, bool plain)
        {
            JsonElement On(string code, bool value) => Good(link.Send("Runtime.callFunctionOn", new
            {
                objectId = r.GetProperty("objectId").GetString(),
                functionDeclaration = code,
                returnByValue = value
            }));
            var made = On(plain ? "function(){return this.f}" : "function(){var o=this.f,k=Object.getOwnPropertyNames(o)[0]||Object.getOwnPropertySymbols(o)[0],d=Object.getOwnPropertyDescriptor(o,k);this.home=o;return d.value||d.get||d.set}", false);
            if (!plain)
            {
                var up = Do("home", false, id);
                if (up.TryGetProperty("objectId", out var h))
                    link.Send("Runtime.callFunctionOn", new
                    {
                        objectId = r.GetProperty("objectId").GetString(),
                        functionDeclaration = "function(p){Object.setPrototypeOf(this.home,p)}",
                        arguments = new[] { new { objectId = h.GetString() } }
                    });
                Drop(up);
            }
            bool bound = On("function(){return this.bound}", true).GetProperty("value").GetBoolean();
            Drop(r);
            Drop(f);
            return (made, bound);
        }
    }
}
