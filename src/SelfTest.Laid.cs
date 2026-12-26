using System;
using System.IO;
using System.Linq;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>Squeezed scripts laid out for reading, and what is changed in them taken back into the game's own text. With LAID=folder also every script there, laid out into folder/out for a JavaScript engine to judge.</summary>
        static void LaidTest()
        {
            void Reads(string what, string raw, params string[] lines)
            {
                var l = Laid.Js(raw);
                Check(what, l.Text == string.Join("\n", lines) && l.Raw == raw, "\n" + l.Text.Replace("\t", "  "));
            }
            Reads("a function", "function f(a,b){if(a>b){return a-1}else return b+\"x\"}f(1,-2);", "function f(a, b) {", "\tif (a > b) {", "\t\treturn a - 1", "\t} else return b + \"x\"", "}", "f(1, -2);");
            Reads("a class", "class A extends B{constructor(){super();this.x=!1}static of(){}get y(){return this.x?1:-1}}", "class A extends B {", "\tconstructor() {", "\t\tsuper();", "\t\tthis.x = !1", "\t}", "\tstatic of() {}", "\tget y() {", "\t\treturn this.x ? 1 : -1", "\t}", "}");
            Reads("a choice", "switch(n){case 1:case 2:a();break;case\"x\":{b()}default:c(n?{d:1}:e)}", "switch (n) {", "\tcase 1:", "\tcase 2:", "\t\ta();", "\t\tbreak;", "\tcase \"x\":", "\t\t{", "\t\t\tb()", "\t\t}", "\tdefault:", "\t\tc(n ? { d: 1 } : e)", "}");
            Reads("several in one", "var a=1,b=function(){return{q:[1,2],r:3}},c;for(var i=0;i<3;i++)a++;do{a--}while(a);try{a()}catch(e){}", "var a = 1,", "\tb = function() {", "\t\treturn { q: [1, 2], r: 3 }", "\t},", "\tc;", "for (var i = 0; i < 3; i++) a++;", "do {", "\ta--", "} while (a);", "try {", "\ta()", "} catch (e) {}");
            Reads("patterns and texts", "if(a)/[\"'/]}/.test(b)&&c();var d=a/2/b,e=`x${f({a:\"}\"})}{`,g=/\\/{/g;", "if (a) /[\"'/]}/.test(b) && c();", "var d = a / 2 / b,", "\te = `x${f({a:\"}\"})}{`,", "\tg = /\\/{/g;");
            Reads("the script's own lines stay", "a=b\n(c)\n/* one\n two */d()\n// three\ne=`q\n  r`;f()", "a = b", "(c)", "/* one", " two */ d()", "// three", "e = `q", "  r`;", "f()");
            Check("what needs it", Laid.Needed(new string('a', 400)) && !Laid.Needed("a();\nb();") && !Laid.Needed(string.Concat(Enumerable.Repeat("a line as people write them;\n", 50))));

            const string raw = "function a(){x();y()}function b(){return 1}function c(){z(`p\nq`)}";
            var laid = Laid.Js(raw);
            string Edit(string old, string now)
            {
                var l = laid.With(laid.Text.Replace(old, now));
                Check("it reads as it was written", l.Text == laid.Text.Replace(old, now));
                var back = raw;
                foreach (var h in Enumerable.Reverse(laid.To(l)))
                    back = back[..h.a] + l.Raw[h.b..h.bEnd] + back[h.aEnd..];
                Check("the places that differ make the one of the other", back == l.Raw, back);
                return l.Raw;
            }
            Check("nothing changed", laid.With(laid.Text).Raw == raw && laid.To(laid).Count == 0);
            var one = Edit("return 1", "return 2");
            Check("only the line that was changed changes", one == "function a(){x();y()}function b(){\n\treturn 2\n}function c(){z(`p\nq`)}", one);
            var two = Edit("\ty()\n", "\ty()\n\tw()\n");
            Check("a new line stays a line of its own", two == "function a(){x();y()\n\tw()\n}function b(){return 1}function c(){z(`p\nq`)}", two);
            var gone = Edit("\tx();\n", "");
            Check("a line taken out", gone == raw.Replace("x();", ""), gone);
            var text = Edit("q`)", "r\nq`)");
            Check("nothing gets into a text of several lines", text == raw.Replace("\nq", "\nr\nq") || text.Contains("`p\nr\nq`"), text);
            var changed = laid.With(laid.Text.Replace("return 1", "return 2"));
            Check("a place is found in both", laid.LineAt(raw.IndexOf("return")) == 5 && changed.LineAt(changed.Raw.IndexOf("z(")) == laid.LineAt(raw.IndexOf("z(")), laid.LineAt(raw.IndexOf("return")) + " " + changed.LineAt(changed.Raw.IndexOf("z(")));
            foreach (var bad in new[] { "", "}", "{", "`${", "\"", "/", "a`${`${1}`}", "((((", "case:", "?:", "\n\n", "/*" })
                Laid.Js(bad);
            Check("broken scripts", true);

            if (Environment.GetEnvironmentVariable("LAID") is not { } dir)
                return;
            Directory.CreateDirectory(Path.Combine(dir, "out"));
            foreach (var f in Directory.GetFiles(dir, "*.js"))
            {
                var t = File.ReadAllText(f).Replace("\r", "");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var l = Laid.Js(t);
                long ms = clock.ElapsedMilliseconds;
                File.WriteAllText(Path.Combine(dir, "out", Path.GetFileName(f)), l.Text);
                Check(Path.GetFileName(f), l.With(l.Text).Raw == t, $"{t.Length / 1024} KB, {t.Count(c => c == '\n') + 1} lines, now {l.Text.Count(c => c == '\n') + 1}, longest {l.Text.Split('\n').Max(x => x.Length)}, {ms} ms");
            }
        }
    }
}
